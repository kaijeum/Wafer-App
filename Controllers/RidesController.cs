using System.Collections.Concurrent;
using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Wafer.Data;
using Wafer.Models;
using Wafer.Models.ViewModels;
using Wafer.Services;

namespace Wafer.Controllers;

[Authorize]
public class RidesController : Controller
{
    private const string PartyCodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789"; // no 0/O/1/I
    private const string OpenStatus = "Open";
    private const int MaxPinAttempts = 5;
    private static readonly TimeSpan PinLockoutDuration = TimeSpan.FromMinutes(10);

    private static readonly Regex PinPattern = new(@"^\d{4}$", RegexOptions.Compiled);

    // Tracks failed PIN attempts per (RideId, UserId) to prevent brute-force guessing without schema changes.
    private static readonly ConcurrentDictionary<string, (int Failures, DateTimeOffset? LockedUntil)> PinAttempts = new();

    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly SafeHubService _safeHubs;

    public RidesController(
        ApplicationDbContext db,
        UserManager<ApplicationUser> userManager,
        SafeHubService safeHubs)
    {
        _db = db;
        _userManager = userManager;
        _safeHubs = safeHubs;
    }

    // ---------------------------------------------------------------
    // Index: Ride Lobby & Smart Match Feed
    // ---------------------------------------------------------------

    [HttpGet]
    public async Task<IActionResult> Index([FromQuery] RideLobbyFilter filter)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user is null) return Challenge();

        filter.RadiusKm = Math.Clamp(filter.RadiusKm <= 0 ? SafeHubService.DefaultRadiusKm : filter.RadiusKm, 0.1, 2.0);
        if (filter.SeaterTier is not (4 or 6)) filter.SeaterTier = null;
        if (!RideOptions.GenderFilters.Contains(filter.GenderFilter ?? string.Empty)) filter.GenderFilter = null;

        // Which of the searcher's pins drive the match.
        var matchDrop = filter.HasDropoff && filter.MatchBy != "Pickup";
        var matchPickup = filter.HasPickup && (filter.MatchBy != "Dropoff" || !filter.HasDropoff);
        if (!matchDrop && !matchPickup)
        {
            matchDrop = filter.HasDropoff;
            matchPickup = filter.HasPickup;
        }

        var cutoff = DateTime.Now.AddMinutes(-30);
        var query = _db.RideSessions
            .AsNoTracking()
            .Where(r => r.Status == OpenStatus && r.DepartureTime >= cutoff);

        if (filter.SeaterTier.HasValue) query = query.Where(r => r.SeaterTier == filter.SeaterTier.Value);
        if (filter.VerifiedOnly) query = query.Where(r => r.VerifiedOnly);
        if (filter.StudentsOnly) query = query.Where(r => r.StudentsOnly);
        if (filter.GenderFilter is not null) query = query.Where(r => r.GenderFilter == filter.GenderFilter);

        // SQL-side bounding box first; exact Haversine below.
        if (matchDrop)
        {
            var box = SafeHubService.BoundingBox(filter.DropoffLat!.Value, filter.DropoffLng!.Value, filter.RadiusKm);
            query = query.Where(r => r.DropoffLatitude >= box.MinLat && r.DropoffLatitude <= box.MaxLat &&
                                     r.DropoffLongitude >= box.MinLng && r.DropoffLongitude <= box.MaxLng);
        }
        if (matchPickup)
        {
            var box = SafeHubService.BoundingBox(filter.PickupLat!.Value, filter.PickupLng!.Value, filter.RadiusKm);
            query = query.Where(r => r.PickupLatitude >= box.MinLat && r.PickupLatitude <= box.MaxLat &&
                                     r.PickupLongitude >= box.MinLng && r.PickupLongitude <= box.MaxLng);
        }

        var rooms = await query
            .Include(r => r.HostUser)
            .Include(r => r.Participants)
            .OrderBy(r => r.DepartureTime)
            .Take(200)
            .ToListAsync();

        var radiusMeters = filter.RadiusKm * 1000;
        var cards = new List<RideCardViewModel>();

        foreach (var ride in rooms)
        {
            double? dropOffset = filter.HasDropoff
                ? SafeHubService.DistanceMeters(filter.DropoffLat!.Value, filter.DropoffLng!.Value, ride.DropoffLatitude, ride.DropoffLongitude)
                : null;
            double? pickupOffset = filter.HasPickup
                ? SafeHubService.DistanceMeters(filter.PickupLat!.Value, filter.PickupLng!.Value, ride.PickupLatitude, ride.PickupLongitude)
                : null;

            if (matchDrop && dropOffset > radiusMeters) continue;
            if (matchPickup && pickupOffset > radiusMeters) continue;

            var mine = ride.Participants.FirstOrDefault(p => p.PassengerUserId == user.Id);
            var filled = CountSeats(ride);
            if (filled >= ride.SeaterTier && mine is null) continue;

            RideHubSuggestion? suggestion = null;
            if (filter.HasDropoff)
            {
                var s = _safeHubs.SuggestCentralLandmark(
                    ride.DropoffLatitude, ride.DropoffLongitude,
                    filter.DropoffLat!.Value, filter.DropoffLng!.Value);
                if (s is not null) suggestion = ToSuggestion(s);
            }

            cards.Add(new RideCardViewModel
            {
                Id = ride.Id,
                HostName = FirstName(ride.HostUser?.FullName),
                HostAvatarUrl = ride.HostUser?.AvatarUrl,
                HostVerified = IsVerified(ride.HostUser),
                HostTrustRating = ride.HostUser?.TrustRating ?? 0,
                OriginHub = ride.OriginHub,
                DestinationHub = ride.DestinationHub,
                ExactLandmark = ride.ExactLandmark,
                DepartureTime = ride.DepartureTime,
                SeatsFilled = filled,
                SeaterTier = ride.SeaterTier,
                PerHeadFare = PerHead(ride),
                DropoffOffsetMeters = dropOffset,
                PickupOffsetMeters = pickupOffset,
                Suggestion = suggestion,
                RequiresHostApproval = ride.RequiresHostApproval,
                VerifiedOnly = ride.VerifiedOnly,
                StudentsOnly = ride.StudentsOnly,
                GenderFilter = ride.GenderFilter,
                IsHost = ride.HostUserId == user.Id,
                IsMember = mine is not null && mine.Status != ParticipantStatus.Rejected,
                IneligibleReason = GetIneligibleReason(ride, user)
            });
        }

        if (filter.HasLocation)
        {
            cards = cards
                .OrderBy(c => matchDrop ? c.DropoffOffsetMeters ?? double.MaxValue : c.PickupOffsetMeters ?? double.MaxValue)
                .ThenBy(c => c.DepartureTime)
                .ToList();
        }

        return View(new RideLobbyViewModel
        {
            Filter = filter,
            Rides = cards,
            Hubs = _safeHubs.AllHubs,
            HasSearched = filter.HasLocation
        });
    }

    // ---------------------------------------------------------------
    // Create
    // ---------------------------------------------------------------

    [HttpGet]
    public IActionResult Create()
    {
        return View(new CreateRideViewModel
        {
            DepartureTime = DateTime.Now.AddMinutes(30),
            Hubs = _safeHubs.AllHubs
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(CreateRideViewModel model)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user is null) return Challenge();

        model.Hubs = _safeHubs.AllHubs;
        if (string.IsNullOrWhiteSpace(model.GenderFilter)) model.GenderFilter = null;

        if (model.GenderFilter is not null &&
            !string.Equals(user.Gender, model.GenderFilter, StringComparison.OrdinalIgnoreCase))
        {
            ModelState.AddModelError(nameof(model.GenderFilter),
                $"You can only host a {model.GenderFilter}-only room if your profile gender matches.");
        }

        if (!ModelState.IsValid) return View(model);

        var perHead = Math.Round(model.EstimatedTotalFare / model.SeaterTier, 2);

        var ride = new RideSession
        {
            HostUserId = user.Id,
            OriginHub = model.OriginHub.Trim(),
            DestinationHub = model.DestinationHub.Trim(),
            ExactLandmark = string.IsNullOrWhiteSpace(model.ExactLandmark) ? null : model.ExactLandmark.Trim(),
            PickupLatitude = model.PickupLatitude,
            PickupLongitude = model.PickupLongitude,
            DropoffLatitude = model.DropoffLatitude,
            DropoffLongitude = model.DropoffLongitude,
            DepartureTime = model.DepartureTime!.Value,
            SeaterTier = model.SeaterTier,
            MaxSeats = model.SeaterTier,
            EstimatedTotalFare = model.EstimatedTotalFare,
            RideProvider = model.RideProvider,
            Status = OpenStatus,
            RequiresHostApproval = model.RequiresHostApproval,
            VerifiedOnly = model.VerifiedOnly,
            StudentsOnly = model.StudentsOnly,
            GenderFilter = model.GenderFilter,
            PartyCode = await GenerateUniquePartyCodeAsync(),
            BoardingPin = RandomNumberGenerator.GetInt32(0, 10_000).ToString("D4")
        };

        ride.Participants.Add(new MatchParticipant
        {
            PassengerUserId = user.Id,
            Status = ParticipantStatus.Approved,
            SplitAmount = perHead
        });

        _db.RideSessions.Add(ride);
        await _db.SaveChangesAsync();

        TempData["RideMessage"] = "Your ride room is open. Share the party code with your Wayfriends.";
        return RedirectToAction(nameof(Details), new { id = ride.Id });
    }

    // ---------------------------------------------------------------
    // Details: Live Ride Room & Safety Pinboard
    // ---------------------------------------------------------------

    [HttpGet]
    public async Task<IActionResult> Details(int id, double? dLat, double? dLng)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user is null) return Challenge();

        var ride = await _db.RideSessions
            .AsNoTracking()
            .Include(r => r.HostUser)
            .Include(r => r.Participants).ThenInclude(p => p.PassengerUser)
            .FirstOrDefaultAsync(r => r.Id == id);
        if (ride is null) return NotFound();

        var isHost = ride.HostUserId == user.Id;
        var mine = ride.Participants.FirstOrDefault(p => p.PassengerUserId == user.Id);
        var isMember = isHost || mine?.Status is ParticipantStatus.Approved or ParticipantStatus.Boarded;

        var hasUserPin = dLat is >= -90 and <= 90 && dLng is >= -180 and <= 180;

        // Conflicting drop-offs first; otherwise the nearest curated hub to the room's drop-off.
        RideHubSuggestion? suggestion = null;
        if (hasUserPin)
        {
            var s = _safeHubs.SuggestCentralLandmark(ride.DropoffLatitude, ride.DropoffLongitude, dLat!.Value, dLng!.Value);
            if (s is not null) suggestion = ToSuggestion(s);
        }
        if (suggestion is null)
        {
            var nearest = _safeHubs.NearestSafeHub(ride.DropoffLatitude, ride.DropoffLongitude);
            if (nearest is { } n)
            {
                suggestion = new RideHubSuggestion
                {
                    Hub = n.Hub,
                    IsConflict = false,
                    WalkFromRoomDropoffMeters = n.Meters
                };
            }
        }

        RideParticipantViewModel ToParticipant(MatchParticipant p) => new()
        {
            ParticipantId = p.Id,
            UserId = p.PassengerUserId,
            FullName = isMember ? p.PassengerUser?.FullName ?? "Wayfriend" : DisplayName(p.PassengerUser?.FullName),
            AvatarUrl = p.PassengerUser?.AvatarUrl,
            IsVerified = IsVerified(p.PassengerUser),
            Classification = p.PassengerUser?.Classification ?? string.Empty,
            TrustRating = p.PassengerUser?.TrustRating ?? 0,
            Status = p.Status,
            IsHost = p.PassengerUserId == ride.HostUserId,
            SplitAmount = p.SplitAmount
        };

        var vm = new RideDetailsViewModel
        {
            Id = ride.Id,
            HostName = FirstName(ride.HostUser?.FullName),
            OriginHub = ride.OriginHub,
            DestinationHub = ride.DestinationHub,
            ExactLandmark = ride.ExactLandmark,
            PickupLatitude = ride.PickupLatitude,
            PickupLongitude = ride.PickupLongitude,
            DropoffLatitude = ride.DropoffLatitude,
            DropoffLongitude = ride.DropoffLongitude,
            DepartureTime = ride.DepartureTime,
            RideProvider = ride.RideProvider,
            Status = ride.Status,
            SeaterTier = ride.SeaterTier,
            SeatsFilled = CountSeats(ride),
            EstimatedTotalFare = ride.EstimatedTotalFare,
            PerHeadFare = PerHead(ride),
            RequiresHostApproval = ride.RequiresHostApproval,
            VerifiedOnly = ride.VerifiedOnly,
            StudentsOnly = ride.StudentsOnly,
            GenderFilter = ride.GenderFilter,
            IsHost = isHost,
            ViewerStatus = mine?.Status,
            ViewerParticipantId = mine?.Id,
            IneligibleReason = GetIneligibleReason(ride, user),
            PartyCode = isMember ? ride.PartyCode : null,
            BoardingPin = isHost ? ride.BoardingPin : null,
            BookingReferenceCode = isMember ? ride.BookingReferenceCode : null,
            Suggestion = suggestion,
            UserDropoffLat = hasUserPin ? dLat : null,
            UserDropoffLng = hasUserPin ? dLng : null,
            Participants = ride.Participants
                .Where(p => p.Status is ParticipantStatus.Approved or ParticipantStatus.Boarded)
                .OrderByDescending(p => p.PassengerUserId == ride.HostUserId)
                .ThenBy(p => p.JoinedAt)
                .Select(ToParticipant)
                .ToList(),
            PendingQueue = isHost
                ? ride.Participants
                    .Where(p => p.Status == ParticipantStatus.Pending)
                    .OrderBy(p => p.JoinedAt)
                    .Select(ToParticipant)
                    .ToList()
                : new List<RideParticipantViewModel>()
        };

        return View(vm);
    }

    // ---------------------------------------------------------------
    // Join / host approval / PIN / booking info
    // ---------------------------------------------------------------

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Join(int id)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user is null) return Challenge();

        // Serializable transaction prevents concurrent Join requests from overbooking the last seat.
        await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable);

        var ride = await _db.RideSessions
            .Include(r => r.Participants)
            .FirstOrDefaultAsync(r => r.Id == id);
        if (ride is null) return NotFound();

        if (ride.Status != OpenStatus)
            return Fail(id, "This ride room is no longer open.");

        if (ride.HostUserId == user.Id)
            return Fail(id, "You're already the host of this room.");

        var existing = ride.Participants.FirstOrDefault(p => p.PassengerUserId == user.Id);
        if (existing is not null)
        {
            return Fail(id, existing.Status == ParticipantStatus.Rejected
                ? "The host declined your request for this room."
                : "You've already joined this room.");
        }

        var reason = GetIneligibleReason(ride, user);
        if (reason is not null) return Fail(id, reason);

        var activeSeats = await _db.MatchParticipants
            .CountAsync(p => p.RideSessionId == id &&
                             (p.Status == ParticipantStatus.Approved || p.Status == ParticipantStatus.Boarded));
        if (activeSeats >= ride.SeaterTier)
            return Fail(id, "Sorry, this ride just filled up!");

        var status = ride.RequiresHostApproval ? ParticipantStatus.Pending : ParticipantStatus.Approved;
        _db.MatchParticipants.Add(new MatchParticipant
        {
            RideSessionId = ride.Id,
            PassengerUserId = user.Id,
            Status = status,
            SplitAmount = PerHead(ride)
        });
        await _db.SaveChangesAsync();
        await tx.CommitAsync();

        TempData["RideMessage"] = status == ParticipantStatus.Pending
            ? "Request sent. The host will approve you shortly."
            : "You're in! Meet your Wayfriends at the hub.";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> ApproveParticipant(int id, int participantId) => ReviewAsync(id, participantId, approve: true);

    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> RejectParticipant(int id, int participantId) => ReviewAsync(id, participantId, approve: false);

    private async Task<IActionResult> ReviewAsync(int rideId, int participantId, bool approve)
    {
        var userId = _userManager.GetUserId(User);

        await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable);

        var ride = await _db.RideSessions
            .Include(r => r.Participants)
            .FirstOrDefaultAsync(r => r.Id == rideId);
        if (ride is null) return NotFound();
        if (ride.HostUserId != userId) return Forbid();

        var participant = ride.Participants.FirstOrDefault(p => p.Id == participantId);
        if (participant is null) return NotFound();
        if (participant.Status != ParticipantStatus.Pending)
            return Fail(rideId, "That request has already been handled.");

        if (approve)
        {
            var activeSeats = await _db.MatchParticipants
                .CountAsync(p => p.RideSessionId == rideId &&
                                 (p.Status == ParticipantStatus.Approved || p.Status == ParticipantStatus.Boarded));
            if (activeSeats >= ride.SeaterTier)
                return Fail(rideId, "The room is full. Reject or wait for a seat to open.");

            participant.Status = ParticipantStatus.Approved;
            participant.SplitAmount = PerHead(ride);
        }
        else
        {
            participant.Status = ParticipantStatus.Rejected;
        }

        await _db.SaveChangesAsync();
        await tx.CommitAsync();

        TempData["RideMessage"] = approve ? "Wayfriend approved." : "Request declined.";
        return RedirectToAction(nameof(Details), new { id = rideId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> VerifyBoardingPin(int id, string? pin)
    {
        var userId = _userManager.GetUserId(User);
        if (string.IsNullOrEmpty(userId)) return Challenge();

        var attemptKey = $"{id}:{userId}";
        var now = DateTimeOffset.UtcNow;

        if (PinAttempts.TryGetValue(attemptKey, out var state) && state.LockedUntil is { } lockedUntil)
        {
            if (lockedUntil > now)
            {
                var minsLeft = Math.Max(1, (int)Math.Ceiling((lockedUntil - now).TotalMinutes));
                return Fail(id, $"Too many wrong PIN attempts. Try again in {minsLeft} minute(s) or confirm directly with your host.");
            }
            PinAttempts.TryRemove(attemptKey, out _);
        }

        var ride = await _db.RideSessions
            .Include(r => r.Participants)
            .FirstOrDefaultAsync(r => r.Id == id);
        if (ride is null) return NotFound();

        var participant = ride.Participants.FirstOrDefault(p => p.PassengerUserId == userId);
        if (participant is null || participant.Status is ParticipantStatus.Pending or ParticipantStatus.Rejected)
            return Forbid();

        if (ride.HostUserId == userId)
            return Fail(id, "You're the host. Share your PIN with your Wayfriends so they can confirm boarding.");

        if (participant.Status == ParticipantStatus.Boarded)
            return Fail(id, "You're already checked in.");

        pin = pin?.Trim();
        if (pin is null || !PinPattern.IsMatch(pin))
            return Fail(id, "Enter the 4-digit boarding PIN.");

        var expected = Encoding.UTF8.GetBytes(ride.BoardingPin);
        var provided = Encoding.UTF8.GetBytes(pin);
        if (!CryptographicOperations.FixedTimeEquals(expected, provided))
        {
            var next = PinAttempts.AddOrUpdate(
                attemptKey,
                _ => (1, null),
                (_, prev) =>
                {
                    var count = prev.Failures + 1;
                    return count >= MaxPinAttempts
                        ? (count, now.Add(PinLockoutDuration))
                        : (count, null);
                });

            var remaining = MaxPinAttempts - next.Failures;
            return Fail(id, remaining > 0
                ? $"That PIN doesn't match ({remaining} attempt(s) left). Check with your host before getting in."
                : "Too many wrong PIN attempts. PIN verification is locked for 10 minutes.");
        }

        PinAttempts.TryRemove(attemptKey, out _);
        participant.Status = ParticipantStatus.Boarded;
        await _db.SaveChangesAsync();

        TempData["RideMessage"] = "PIN verified. You're checked in. Ride safe!";
        return RedirectToAction(nameof(Details), new { id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateBookingInfo(int id, string? bookingReferenceCode)
    {
        var userId = _userManager.GetUserId(User);

        var ride = await _db.RideSessions.FirstOrDefaultAsync(r => r.Id == id);
        if (ride is null) return NotFound();
        if (ride.HostUserId != userId) return Forbid();

        var value = bookingReferenceCode?.Trim().ToUpperInvariant();
        if (value is { Length: > 50 })
            return Fail(id, "Booking reference / plate number must be 50 characters or fewer.");

        ride.BookingReferenceCode = string.IsNullOrEmpty(value) ? null : value;
        await _db.SaveChangesAsync();

        TempData["RideMessage"] = "Vehicle pinboard updated.";
        return RedirectToAction(nameof(Details), new { id });
    }

    // ---------------------------------------------------------------
    // Helpers
    // ---------------------------------------------------------------

    private IActionResult Fail(int rideId, string message)
    {
        TempData["RideError"] = message;
        return RedirectToAction(nameof(Details), new { id = rideId });
    }

    private async Task<string> GenerateUniquePartyCodeAsync()
    {
        while (true)
        {
            var code = string.Create(6, 0, static (span, _) =>
            {
                for (var i = 0; i < span.Length; i++)
                    span[i] = PartyCodeAlphabet[RandomNumberGenerator.GetInt32(PartyCodeAlphabet.Length)];
            });

            if (!await _db.RideSessions.AnyAsync(r => r.PartyCode == code)) return code;
        }
    }

    /// <summary>Seats taken: approved or boarded participants (host included).</summary>
    private static int CountSeats(RideSession ride) =>
        ride.Participants.Count(p => p.Status is ParticipantStatus.Approved or ParticipantStatus.Boarded);

    private static decimal PerHead(RideSession ride) =>
        ride.SeaterTier > 0 ? Math.Round(ride.EstimatedTotalFare / ride.SeaterTier, 2) : 0;

    private static bool IsVerified(ApplicationUser? user) =>
        string.Equals(user?.VerificationStatus, RideOptions.VerifiedStatus, StringComparison.OrdinalIgnoreCase);

    /// <summary>Returns why this user can't join the room, or null when they can.</summary>
    private static string? GetIneligibleReason(RideSession ride, ApplicationUser user)
    {
        if (ride.VerifiedOnly && !IsVerified(user))
            return "Verified Wayfriends only. Finish ID verification to join.";

        if (ride.StudentsOnly &&
            !string.Equals(user.Classification, RideOptions.StudentClassification, StringComparison.OrdinalIgnoreCase))
            return "This room is for students only.";

        if (!string.IsNullOrEmpty(ride.GenderFilter) &&
            !string.Equals(user.Gender, ride.GenderFilter, StringComparison.OrdinalIgnoreCase))
            return $"This room is {ride.GenderFilter.ToLowerInvariant()}-only.";

        return null;
    }

    private static RideHubSuggestion ToSuggestion(SafeHubSuggestion s) => new()
    {
        Hub = s.Hub,
        IsConflict = true,
        ConflictMeters = s.ConflictMeters,
        WalkFromRoomDropoffMeters = s.WalkFromRoomDropoffMeters,
        WalkFromUserPinMeters = s.WalkFromUserPinMeters
    };

    private static string FirstName(string? fullName) =>
        string.IsNullOrWhiteSpace(fullName) ? "Wayfriend" : fullName.Trim().Split(' ')[0];

    /// <summary>First name plus last initial, for viewers who aren't in the room.</summary>
    private static string DisplayName(string? fullName)
    {
        if (string.IsNullOrWhiteSpace(fullName)) return "Wayfriend";
        var parts = fullName.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length > 1 ? $"{parts[0]} {parts[^1][0]}." : parts[0];
    }
}