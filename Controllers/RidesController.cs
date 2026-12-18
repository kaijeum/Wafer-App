using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Wafer.Data;
using Wafer.Hubs;
using Wafer.Models;
using Wafer.Services;

namespace Wafer.Controllers;

[Authorize]
public class RidesController : Controller
{
    private static readonly SemaphoreSlim MatchmakingLock = new(1, 1);
    private static readonly string[] ActiveRideStatuses = { "Open", "Matched", "BookingConfirmed", "Boarded" };

    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IHubContext<RideHub> _hub;

    public RidesController(ApplicationDbContext db, UserManager<ApplicationUser> userManager, IHubContext<RideHub> hub)
    {
        _db = db;
        _userManager = userManager;
        _hub = hub;
    }

    public static string NormalizePartyCode(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
        return Regex.Replace(raw.Trim(), @"[\s#\[\]\-]", "").ToUpperInvariant();
    }

    private async Task<string> GenerateUniquePartyCodeAsync(string? preferredCandidate = null)
    {
        var normalized = NormalizePartyCode(preferredCandidate);
        if (!string.IsNullOrWhiteSpace(normalized) &&
            Regex.IsMatch(normalized, @"^[A-Z0-9]{6,12}$"))
        {
            var exists = await _db.RideSessions.AnyAsync(r => r.PartyCode.ToUpper() == normalized);
            if (!exists)
                return normalized;
        }

        for (var attempt = 0; attempt < 20; attempt++)
        {
            var code = $"WF{Random.Shared.Next(100000, 999999)}";
            if (!await _db.RideSessions.AnyAsync(r => r.PartyCode.ToUpper() == code))
                return code;
        }

        return $"WF{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}";
    }

    /// <summary>
    /// Cleans up expired or abandoned open sessions without deleting any history or participant records.
    /// </summary>
    private async Task CleanupExpiredSessionsAsync()
    {
        var now = DateTime.UtcNow;
        var openSessions = await _db.RideSessions
            .Include(r => r.Participants)
            .Where(r => r.Status == "Open" || r.Status == "Matched" || r.Status == "BookingConfirmed" || r.Status == "Boarded")
            .ToListAsync();

        var changed = false;
        foreach (var s in openSessions)
        {
            var depUtc = WayferTimeHelper.EnsureUtc(s.DepartureTime);
            var createdUtc = WayferTimeHelper.EnsureUtc(s.CreatedAt);
            var acceptedCount = s.Participants.Count(p => p.Status == "Accepted");
            var isUpcoming = string.Equals(s.BookingUrgency, "Upcoming", StringComparison.OrdinalIgnoreCase);

            var isExpiredUpcoming = isUpcoming && !s.HostBooked && depUtc < now.AddMinutes(-30);
            var isAbandonedUrgentSolo = !isUpcoming && acceptedCount == 0 && !s.HostBooked && createdUtc < now.AddMinutes(-45);

            // Any ride whose departure was long ago is over, whatever its state, so it can never be joined again.
            var longPast = depUtc < now.AddHours(-2);
            // An unbooked party that missed its departure by 30+ minutes is dead (also covers urgent parties that did get members).
            var missedDeparture = s.Status == "Open" && !s.HostBooked && depUtc < now.AddMinutes(-30);

            if (longPast && s.Status is "Boarded" or "BookingConfirmed")
            {
                s.Status = "Completed";
                changed = true;
            }
            else if (longPast || missedDeparture || isExpiredUpcoming || isAbandonedUrgentSolo)
            {
                s.Status = "Expired";
                changed = true;
            }
        }

        if (changed)
        {
            await _db.SaveChangesAsync();
            await _hub.Clients.Group("discover-lobby").SendAsync("PartyListUpdated");
        }
    }

    /// <summary>
    /// Returns the user's current active ride session (either as host or as an accepted/pending participant), if any.
    /// </summary>
    private async Task<RideSession?> GetUserActiveSessionAsync(string userId, int? excludeSessionId = null)
    {
        return await _db.RideSessions
            .Include(r => r.Participants)
            .Where(r => (!excludeSessionId.HasValue || r.Id != excludeSessionId.Value) &&
                        ActiveRideStatuses.Contains(r.Status) &&
                        (r.HostUserId == userId ||
                         r.Participants.Any(p => p.PassengerUserId == userId && p.Status != "Rejected")))
            .OrderByDescending(r => r.CreatedAt)
            .FirstOrDefaultAsync();
    }

    public async Task<IActionResult> Discover(
        string? q = null,
        int? selectedId = null,
        string? destination = null,
        double? destLat = null,
        double? destLng = null,
        double? pickupLat = null,
        double? pickupLng = null,
        string? pickup = null,
        double? radiusKm = null)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return RedirectToAction("Login", "Account");

        await CleanupExpiredSessionsAsync();
        await ApplyRouteToUserAsync(user, pickup, pickupLat, pickupLng, destination, destLat, destLng, radiusKm);

        var straightKm = FareCalculator.CalculateHaversineKm(user.PickupLat, user.PickupLng, user.DestLat, user.DestLng);
        var roadKm = FareCalculator.EstimateRoadDistanceKm(straightKm);
        var defaultRadius = FareCalculator.CalculateDefaultRadiusKm(roadKm);
        var activeRadius = radiusKm.HasValue && radiusKm.Value >= 0.5
            ? Math.Clamp(Math.Round(radiusKm.Value, 1), 0.5, 25.0)
            : (user.SearchRadiusKm >= 0.5 ? user.SearchRadiusKm : defaultRadius);

        if (Math.Abs(user.SearchRadiusKm - activeRadius) > 0.05)
        {
            user.SearchRadiusKm = activeRadius;
            await _userManager.UpdateAsync(user);
        }

        var enriched = await BuildLivePartiesAsync(user, activeRadius, q);
        var fare4 = FareCalculator.CalculateGrabFare(roadKm, null, 4);
        var fare6 = FareCalculator.CalculateGrabFare(roadKm, null, 6);
        var activeSession = await GetUserActiveSessionAsync(user.Id);

        ViewBag.SearchQuery = q ?? "";
        ViewBag.Pickup = !string.IsNullOrWhiteSpace(pickup) ? pickup : user.Location;
        ViewBag.PickupLat = user.PickupLat;
        ViewBag.PickupLng = user.PickupLng;
        ViewBag.Destination = !string.IsNullOrWhiteSpace(destination) ? destination : user.Destination;
        ViewBag.DestLat = user.DestLat;
        ViewBag.DestLng = user.DestLng;
        ViewBag.RadiusKm = activeRadius;
        ViewBag.DefaultRadiusKm = defaultRadius;
        ViewBag.TripDistanceKm = roadKm;
        ViewBag.Fare4 = fare4;
        ViewBag.Fare6 = fare6;
        ViewBag.WalletBalance = user.WalletBalance;
        ViewBag.GenderPreference = string.IsNullOrWhiteSpace(user.GenderPreference) ? "Anyone" : user.GenderPreference;
        ViewBag.CurrentUserGender = user.Gender ?? "";
        ViewBag.SelectedParty = enriched.FirstOrDefault(p => p.Id == selectedId) ?? enriched.FirstOrDefault();
        ViewBag.ActiveSessionId = activeSession?.Id;
        ViewBag.ActiveSessionCode = activeSession?.PartyCode;
        ViewBag.ActiveSessionStatus = activeSession != null
            ? WayferTimeHelper.MapRideStage(activeSession.Status, 1 + activeSession.Participants.Count(p => p.Status == "Accepted"), activeSession.SeaterTier).DisplayLabel
            : null;

        return View(enriched);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateGenderPreference(string? preference)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Unauthorized();

        var allowed = new[] { "Anyone", "Same sex as you", "Same age as you" };
        var clean = allowed.FirstOrDefault(a => string.Equals(a, (preference ?? "").Trim(), StringComparison.OrdinalIgnoreCase)) ?? "Anyone";
        user.GenderPreference = clean;
        await _userManager.UpdateAsync(user);

        if (IsAjaxOrJsonRequest())
        {
            return Json(new { ok = true, preference = clean });
        }

        TempData["ToastMessage"] = $"Matching preference set to {clean}.";
        return RedirectToAction(nameof(Discover));
    }

    [HttpGet]
    public async Task<IActionResult> NearbyParties(
        double lat,
        double lng,
        double? destLat = null,
        double? destLng = null,
        double? radiusKm = null,
        string? q = null)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Unauthorized();

        await CleanupExpiredSessionsAsync();

        var dLat = destLat ?? user.DestLat;
        var dLng = destLng ?? user.DestLng;
        var straightKm = FareCalculator.CalculateHaversineKm(lat, lng, dLat, dLng);
        var roadKm = FareCalculator.EstimateRoadDistanceKm(straightKm);
        var defaultRadius = FareCalculator.CalculateDefaultRadiusKm(roadKm);
        var activeRadius = radiusKm.HasValue && radiusKm.Value >= 0.5
            ? Math.Clamp(Math.Round(radiusKm.Value, 1), 0.5, 25.0)
            : defaultRadius;

        user.PickupLat = lat;
        user.PickupLng = lng;
        user.DestLat = dLat;
        user.DestLng = dLng;
        user.SearchRadiusKm = activeRadius;

        var parties = await BuildLivePartiesAsync(user, activeRadius, q);
        var fare4 = FareCalculator.CalculateGrabFare(roadKm, null, 4);
        var fare6 = FareCalculator.CalculateGrabFare(roadKm, null, 6);

        return Json(new
        {
            radiusKm = activeRadius,
            defaultRadiusKm = defaultRadius,
            tripDistanceKm = roadKm,
            fare4,
            fare6,
            parties = parties.Select(p => new
            {
                id = p.Id,
                hostId = p.HostId,
                hostName = p.HostName,
                hostInitials = p.HostInitials,
                hostAvatarUrl = p.HostAvatarUrl,
                hostMbti = p.HostMbti,
                origin = p.Origin,
                originLat = p.OriginLat,
                originLng = p.OriginLng,
                destination = p.Destination,
                destLat = p.DestLat,
                destLng = p.DestLng,
                vehicleLabel = p.VehicleLabel,
                seaterTier = p.SeaterTier,
                occupiedSeats = p.OccupiedSeats,
                distanceLabel = p.DistanceLabel,
                distanceMeters = p.DistanceMeters,
                proximityMinutes = p.ProximityMinutes,
                proximityLabel = p.ProximityLabel,
                matchScore = p.MatchScore,
                inRadius = p.InRadius,
                isCompatible = p.IsCompatible,
                incompatibilityReason = p.IncompatibilityReason,
                badgeText = p.BadgeText,
                isUrgent = p.IsUrgent,
                seatsAvailable = p.SeatsAvailable,
                takenSeats = p.TakenSeats,
                estimatedFare = p.EstimatedFare,
                peakHighFare = p.PeakHighFare,
                splitFare = p.SplitFare,
                splitFareHigh = p.SplitFareHigh,
                currentSplitFare = p.CurrentSplitFare,
                departureLabel = p.DepartureLabel,
                departureTimeUtc = p.DepartureTimeUtc,
                bookingUrgency = p.BookingUrgency,
                requiresHostApproval = p.RequiresHostApproval,
                partyCode = p.PartyCode,
                members = p.Members.Select(m => new
                {
                    userId = m.UserId,
                    fullName = m.FullName,
                    firstName = m.FirstName,
                    initials = m.Initials,
                    avatarUrl = m.AvatarUrl,
                    destination = m.Destination,
                    mbti = m.Mbti,
                    gender = m.Gender,
                    genderPreference = m.GenderPreference,
                    seat = m.Seat,
                    isHost = m.IsHost,
                    hasBooked = m.HasBooked,
                    hasBoarded = m.HasBoarded,
                    avatarBg = m.AvatarBg
                }),
                preference = p.Preference,
                notes = p.Notes,
                joined = p.Joined,
                isHost = p.IsHost
            })
        });
    }

    [HttpPost]
    public async Task<IActionResult> UpdateRoute([FromBody] RouteUpdateRequest req)
    {
        if (req == null) return BadRequest();
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Unauthorized();

        await ApplyRouteToUserAsync(user, req.Pickup, req.PickupLat, req.PickupLng, req.Destination, req.DestLat, req.DestLng, req.RadiusKm);

        var straightKm = FareCalculator.CalculateHaversineKm(user.PickupLat, user.PickupLng, user.DestLat, user.DestLng);
        var roadKm = req.DistanceKm.HasValue && req.DistanceKm.Value > 0
            ? Math.Round(req.DistanceKm.Value, 2)
            : FareCalculator.EstimateRoadDistanceKm(straightKm);
        var defaultRadius = FareCalculator.CalculateDefaultRadiusKm(roadKm);
        var activeRadius = req.RadiusKm.HasValue && req.RadiusKm.Value >= 0.5
            ? Math.Clamp(Math.Round(req.RadiusKm.Value, 1), 0.5, 25.0)
            : defaultRadius;

        user.SearchRadiusKm = activeRadius;
        await _userManager.UpdateAsync(user);

        var fare = FareCalculator.CalculateGrabFare(roadKm, req.DurationMinutes, 4);

        return Json(new
        {
            ok = true,
            radiusKm = activeRadius,
            defaultRadiusKm = defaultRadius,
            fare
        });
    }

    /// <summary>
    /// Instant Matchmaking: atomically finds the best compatible open session within the user's search radius
    /// and adds the user without duplicate sessions or race conditions.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> InstantMatch(int seaterTier = 0, string? paymentMethod = "Wallet")
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return RedirectToAction("Login", "Account");

        if (seaterTier != 0 && !FareCalculator.IsSupportedVehicleTier(seaterTier))
        {
            if (IsAjaxOrJsonRequest())
                return BadRequest(new { ok = false, error = "Unsupported vehicle type. Only 4-Seater and 6-Seater are supported." });
            TempData["ToastMessage"] = "Unsupported vehicle type. Please choose 4-Seater or 6-Seater.";
            return RedirectToAction(nameof(Discover));
        }

        await MatchmakingLock.WaitAsync();
        try
        {
            await CleanupExpiredSessionsAsync();

            var busySession = await GetUserActiveSessionAsync(user.Id);
            if (busySession != null)
            {
                TempData["ToastMessage"] = $"You are already in active session {busySession.PartyCode}.";
                return RedirectToAction(nameof(MyParty), new { id = busySession.Id });
            }

            // Instant Party pairs ONLY users who pressed Instant Party (no pre-existing/default parties).
            var tier = seaterTier == 6 ? 6 : 4;
            InstantQueue.RemoveAll(q => (DateTime.UtcNow - q.At).TotalMinutes > 10);
            InstantQueue.RemoveAll(q => q.UserId == user.Id);
            InstantQueue.Add((user.Id, tier, DateTime.UtcNow));

            var group = InstantQueue.Where(q => q.Tier == tier).OrderBy(q => q.At).Take(tier).ToList();
            if (group.Count < tier)
            {
                TempData["InstantNoMatch"] = "1";
                return RedirectToAction(nameof(Discover));
            }

            var ids = group.Select(g => g.UserId).ToList();
            var users = await _db.Users.Where(u => ids.Contains(u.Id)).ToListAsync();
            var ordered = ids.Select(id => users.FirstOrDefault(u => u.Id == id)).Where(u => u != null).Select(u => u!).ToList();

            // Drop anyone who became busy in the meantime
            var ready = new List<ApplicationUser>();
            foreach (var u in ordered)
            {
                if (await GetUserActiveSessionAsync(u.Id) == null) ready.Add(u);
                else InstantQueue.RemoveAll(q => q.UserId == u.Id);
            }
            if (ready.Count < tier)
            {
                TempData["InstantNoMatch"] = "1";
                return RedirectToAction(nameof(Discover));
            }

            var host = ready[0];
            var straightKm = FareCalculator.CalculateHaversineKm(host.PickupLat, host.PickupLng, host.DestLat, host.DestLng);
            var roadKm = FareCalculator.EstimateRoadDistanceKm(straightKm);
            var fare = FareCalculator.CalculateGrabFare(roadKm, null, tier);
            var seats = tier == 6 ? new[] { "L1", "L2", "M1", "R1", "L3", "R2" } : new[] { "L1", "L2", "M1", "R2" };
            var split = Math.Ceiling(fare.EstimatedTotal / tier);

            var session = new RideSession
            {
                HostUserId = host.Id,
                OriginHub = DbStringHelper.Truncate(string.IsNullOrWhiteSpace(host.Location) ? "Pickup point" : host.Location, 150),
                DestinationHub = DbStringHelper.Truncate(string.IsNullOrWhiteSpace(host.Destination) ? "Destination" : host.Destination, 150),
                PickupLatitude = host.PickupLat,
                PickupLongitude = host.PickupLng,
                DropoffLatitude = host.DestLat,
                DropoffLongitude = host.DestLng,
                DepartureTime = DateTime.UtcNow.AddMinutes(10),
                BookingUrgency = "Urgent",
                RequiresHostApproval = false,
                MaxSeats = tier,
                SeaterTier = tier,
                EstimatedTotalFare = fare.EstimatedTotal,
                RideProvider = "GrabCar",
                Status = "Open",
                PartyCode = DbStringHelper.Truncate(await GenerateUniquePartyCodeAsync(null), 12),
                BoardingPin = Random.Shared.Next(1000, 9999).ToString(),
                GenderFilter = "Anyone",
                HostSeat = seats[0],
                Notes = "Instant Party"
            };
            _db.RideSessions.Add(session);
            await _db.SaveChangesAsync();

            for (var i = 1; i < ready.Count; i++)
            {
                _db.MatchParticipants.Add(new MatchParticipant
                {
                    RideSessionId = session.Id,
                    PassengerUserId = ready[i].Id,
                    SplitAmount = split,
                    Status = "Accepted",
                    ChosenSeat = seats[i],
                    PaymentMethod = "Wallet",
                    JoinedAt = DateTime.UtcNow
                });
            }
            _db.ChatMessages.Add(new ChatMessage
            {
                RideSessionId = session.Id,
                SenderUserId = host.Id,
                IsSystem = true,
                Content = $"Instant Party {session.PartyCode} formed with the first {tier} Wayfriends."
            });
            await _db.SaveChangesAsync();

            InstantQueue.RemoveAll(q => ready.Any(r => r.Id == q.UserId));
            InstantMatched[session.Id] = ready.Select(r => r.Id).ToList();
            foreach (var r in ready) InstantResults[r.Id] = session.Id;

            await CompleteMatchAndGenerateChatAsync(session);
            await _hub.Clients.Group("discover-lobby").SendAsync("PartyListUpdated");
            TempData["MatchJustCompleted"] = "true";
            return RedirectToAction(nameof(MyParty), new { id = session.Id });
        }
        finally
        {
            MatchmakingLock.Release();
        }
    }

    private static readonly List<(string UserId, int Tier, DateTime At)> InstantQueue = new();
    private static readonly Dictionary<int, List<string>> InstantMatched = new();
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, int> InstantResults = new();

    [HttpGet]
    public async Task<IActionResult> InstantStatus()
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Unauthorized();
        if (InstantResults.TryRemove(user.Id, out var rideId))
            return Json(new { state = "matched", rideId, url = Url.Action(nameof(MyParty), new { id = rideId }) });
        await MatchmakingLock.WaitAsync();
        try
        {
            InstantQueue.RemoveAll(q => (DateTime.UtcNow - q.At).TotalMinutes > 10);
            var me = InstantQueue.FirstOrDefault(q => q.UserId == user.Id);
            if (me.UserId == null) return Json(new { state = "idle" });
            var count = InstantQueue.Count(q => q.Tier == me.Tier);
            return Json(new { state = "queued", count = Math.Min(count, me.Tier), needed = me.Tier });
        }
        finally { MatchmakingLock.Release(); }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> InstantCancel()
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return RedirectToAction("Login", "Account");
        await MatchmakingLock.WaitAsync();
        try { InstantQueue.RemoveAll(q => q.UserId == user.Id); }
        finally { MatchmakingLock.Release(); }
        TempData["ToastMessage"] = "You left the Instant Party queue.";
        return RedirectToAction(nameof(Discover));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> JoinParty(int id, string? seat = null, string? paymentMethod = "Wallet")
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return RedirectToAction("Login", "Account");

        await MatchmakingLock.WaitAsync();
        try
        {
            await CleanupExpiredSessionsAsync();
            return await ExecuteJoinSessionLockedAsync(user, id, seat, paymentMethod, joinedViaCode: false);
        }
        finally
        {
            MatchmakingLock.Release();
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> JoinByCode(string partyCode)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return RedirectToAction("Login", "Account");

        var code = NormalizePartyCode(partyCode);
        if (string.IsNullOrWhiteSpace(code))
        {
            if (IsAjaxOrJsonRequest())
                return BadRequest(new { ok = false, error = "Please enter a valid party code." });
            TempData["ToastMessage"] = "Please enter a valid party code.";
            return RedirectToAction(nameof(Discover));
        }

        if (!Regex.IsMatch(code, @"^[A-Z0-9]{4,12}$"))
        {
            if (IsAjaxOrJsonRequest())
                return BadRequest(new { ok = false, error = $"Invalid party code format '{code}'." });
            TempData["ToastMessage"] = $"Invalid party code format '{code}'.";
            return RedirectToAction(nameof(Discover));
        }

        await MatchmakingLock.WaitAsync();
        try
        {
            await CleanupExpiredSessionsAsync();

            var session = await _db.RideSessions
                .Include(r => r.HostUser)
                .Include(r => r.Participants)
                .OrderByDescending(r => r.CreatedAt)
                .FirstOrDefaultAsync(r => r.PartyCode != null && r.PartyCode.ToUpper() == code);

            if (session == null)
            {
                if (IsAjaxOrJsonRequest())
                    return NotFound(new { ok = false, error = $"Party code '{code}' does not exist." });
                TempData["ToastMessage"] = $"Invalid party code '{code}'. No matching ride session was found.";
                return RedirectToAction(nameof(Discover));
            }

            return await ExecuteJoinSessionLockedAsync(user, session.Id, null, "Wallet", joinedViaCode: true);
        }
        finally
        {
            MatchmakingLock.Release();
        }
    }

    private async Task<IActionResult> ExecuteJoinSessionLockedAsync(
        ApplicationUser user,
        int sessionId,
        string? requestedSeat,
        string? paymentMethod,
        bool joinedViaCode)
    {
        var session = await _db.RideSessions
            .Include(r => r.HostUser)
            .Include(r => r.Participants).ThenInclude(p => p.PassengerUser)
            .FirstOrDefaultAsync(r => r.Id == sessionId);

        if (session == null)
        {
            TempData["ToastMessage"] = "Ride session was not found.";
            return RedirectToAction(nameof(Discover));
        }

        if (session.HostUserId == user.Id)
        {
            TempData["ToastMessage"] = $"You are already hosting party {session.PartyCode}.";
            return RedirectToAction(nameof(MyParty), new { id = session.Id });
        }

        var existingPart = session.Participants.FirstOrDefault(p => p.PassengerUserId == user.Id);
        if (existingPart != null && existingPart.Status != "Rejected")
        {
            TempData["ToastMessage"] = $"You have already joined {session.HostUser?.FullName ?? "this"}'s party ({session.PartyCode}).";
            return RedirectToAction(nameof(MyParty), new { id = session.Id });
        }

        if (existingPart != null && existingPart.Status == "Rejected" && !joinedViaCode)
        {
            TempData["ToastMessage"] = "Your previous request for this party was declined by the host.";
            return RedirectToAction(nameof(Discover));
        }

        if (session.Status == "Cancelled")
        {
            TempData["ToastMessage"] = $"Party {session.PartyCode} was cancelled by the host.";
            return RedirectToAction(nameof(Discover));
        }
        if (session.Status == "Expired")
        {
            TempData["ToastMessage"] = $"Party {session.PartyCode} has expired.";
            return RedirectToAction(nameof(Discover));
        }
        if (session.Status is "Completed" or "Boarded")
        {
            TempData["ToastMessage"] = $"Party {session.PartyCode} has already departed or completed.";
            return RedirectToAction(nameof(Discover));
        }

        // Prevent already-matched or busy users from joining multiple sessions at once
        var otherActive = await GetUserActiveSessionAsync(user.Id, excludeSessionId: session.Id);
        if (otherActive != null)
        {
            TempData["ToastMessage"] = $"You already have an active ride session ({otherActive.PartyCode}). Leave or complete it first.";
            return RedirectToAction(nameof(MyParty), new { id = otherActive.Id });
        }

        var activeParticipants = session.Participants.Where(p => p.Status != "Rejected").ToList();
        var activeCount = 1 + activeParticipants.Count;
        if (activeCount >= session.SeaterTier)
        {
            TempData["ToastMessage"] = $"Party {session.PartyCode} is already full ({session.SeaterTier}/{session.SeaterTier} seats).";
            return RedirectToAction(nameof(Discover), new { selectedId = session.Id });
        }

        if (!joinedViaCode)
        {
            var distKm = FareCalculator.CalculateHaversineKm(user.PickupLat, user.PickupLng, session.PickupLatitude, session.PickupLongitude);
            var activeRadius = user.SearchRadiusKm >= 0.5 ? user.SearchRadiusKm : 1.8;
            if (distKm > activeRadius)
            {
                TempData["ToastMessage"] = $"Your pickup point is outside the {activeRadius:0.0} km search radius.";
                return RedirectToAction(nameof(Discover), new { selectedId = session.Id });
            }

            var (compatible, incompatReason) = CheckCompatibility(user, session);
            if (!compatible)
            {
                TempData["ToastMessage"] = $"Cannot join: {incompatReason ?? "Incompatible preference"}.";
                return RedirectToAction(nameof(Discover), new { selectedId = session.Id });
            }
        }

        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { session.HostSeat };
        foreach (var p in activeParticipants)
            taken.Add(p.ChosenSeat);

        var allSeats = session.SeaterTier == 6
            ? new[] { "L1", "L2", "M1", "R1", "L3", "R2" }
            : new[] { "L1", "L2", "M1", "R2" };
        var chosenSeat = !string.IsNullOrWhiteSpace(requestedSeat) &&
                         allSeats.Contains(requestedSeat.Trim(), StringComparer.OrdinalIgnoreCase) &&
                         !taken.Contains(requestedSeat.Trim())
            ? requestedSeat.Trim().ToUpperInvariant()
            : allSeats.FirstOrDefault(s => !taken.Contains(s)) ?? "R2";

        var payMethod = string.Equals(paymentMethod, "Cash", StringComparison.OrdinalIgnoreCase) ? "Cash" : "Wallet";
        // Joining via explicit party code bypasses approval queue; standard join respects RequiresHostApproval
        var initialStatus = (!joinedViaCode && session.RequiresHostApproval) ? "Pending" : "Accepted";
        var splitFare = Math.Ceiling(session.EstimatedTotalFare / Math.Max(1, session.SeaterTier));

        if (existingPart != null && existingPart.Status == "Rejected" && joinedViaCode)
        {
            existingPart.Status = "Accepted";
            existingPart.ChosenSeat = DbStringHelper.Truncate(chosenSeat, 10);
            existingPart.SplitAmount = splitFare;
            existingPart.PaymentMethod = payMethod;
            existingPart.JoinedAt = DateTime.UtcNow;
        }
        else
        {
            _db.MatchParticipants.Add(new MatchParticipant
            {
                RideSessionId = session.Id,
                PassengerUserId = user.Id,
                SplitAmount = splitFare,
                Status = initialStatus,
                ChosenSeat = DbStringHelper.Truncate(chosenSeat, 10),
                PaymentMethod = payMethod,
                JoinedAt = DateTime.UtcNow
            });
        }

        var joinMsgContent = initialStatus == "Pending"
            ? $"{user.FullName} requested to join the party (Seat {chosenSeat})."
            : (joinedViaCode
                ? $"{user.FullName} joined via Party Code {session.PartyCode} (Seat {chosenSeat})."
                : $"{user.FullName} joined the party (Seat {chosenSeat}).");

        var sysMsg = new ChatMessage
        {
            RideSessionId = session.Id,
            SenderUserId = user.Id,
            IsSystem = true,
            Content = DbStringHelper.Truncate(joinMsgContent, 1000)
        };
        _db.ChatMessages.Add(sysMsg);
        await _db.SaveChangesAsync();

        var totalAccepted = 1 + await _db.MatchParticipants.CountAsync(p => p.RideSessionId == session.Id && p.Status == "Accepted");
        var matchJustCompleted = false;
        if (initialStatus == "Accepted" && totalAccepted >= session.SeaterTier && session.Status == "Open")
        {
            await CompleteMatchAndGenerateChatAsync(session);
            TempData["MatchJustCompleted"] = "true";
            matchJustCompleted = true;
        }

        await _hub.Clients.Group("discover-lobby").SendAsync("PartyListUpdated");
        if (!matchJustCompleted)
        {
            await _hub.Clients.Group($"ride-{session.Id}").SendAsync("PartyListUpdated");
        }
        await _hub.Clients.Group($"ride-{session.Id}").SendAsync("ReceiveMessage", new
        {
            id = sysMsg.Id,
            senderUserId = user.Id,
            senderName = user.FullName,
            initials = GetInitials(user.FullName),
            avatarUrl = AvatarHelper.CleanUrl(user.AvatarUrl),
            isSystem = true,
            content = joinMsgContent,
            sentAt = sysMsg.SentAt,
            timeLabel = WayferTimeHelper.FormatShortTime(sysMsg.SentAt)
        });

        await BroadcastRideMembersAndStatusAsync(session.Id);

        TempData["ToastMessage"] = initialStatus == "Pending"
            ? $"Request sent to {session.HostUser?.FullName}! Waiting for host approval."
            : $"Joined {session.HostUser?.FullName}'s party ({session.PartyCode}, Seat {chosenSeat}) • Est. share ₱{splitFare:0}.";

        return RedirectToAction(nameof(MyParty), new { id = session.Id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> LockMatch(int id)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return RedirectToAction("Login", "Account");

        await MatchmakingLock.WaitAsync();
        try
        {
            var session = await _db.RideSessions
                .Include(r => r.HostUser)
                .Include(r => r.Participants).ThenInclude(p => p.PassengerUser)
                .FirstOrDefaultAsync(r => r.Id == id && r.HostUserId == user.Id);

            if (session == null)
                return RedirectToAction(nameof(MyParty));

            var acceptedCount = 1 + session.Participants.Count(p => p.Status == "Accepted");
            if (acceptedCount < 2)
            {
                TempData["ToastMessage"] = "At least 1 Wayfriend must join before locking the match.";
                return RedirectToAction(nameof(MyParty), new { id });
            }

            if (session.Status == "Open")
            {
                // Recalculate fair split across confirmed riders
                var newSplit = Math.Ceiling(session.EstimatedTotalFare / acceptedCount);
                foreach (var p in session.Participants.Where(p => p.Status == "Accepted"))
                {
                    p.SplitAmount = newSplit;
                }
                await CompleteMatchAndGenerateChatAsync(session);
                TempData["MatchJustCompleted"] = "true";
                await _hub.Clients.Group("discover-lobby").SendAsync("PartyListUpdated");
            }

            return RedirectToAction(nameof(MyParty), new { id });
        }
        finally
        {
            MatchmakingLock.Release();
        }
    }

    /// <summary>
    /// PART 3A: Individual Booking Confirmation ("I've Booked My Ride").
    /// Stored persistently per participant; only authorized accepted members/host can update their own status.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ConfirmBooking(int id, string? bookingReference = null, string? returnTo = null)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Unauthorized();

        await MatchmakingLock.WaitAsync();
        try
        {
            var session = await _db.RideSessions
                .Include(r => r.HostUser)
                .Include(r => r.Participants).ThenInclude(p => p.PassengerUser)
                .FirstOrDefaultAsync(r => r.Id == id);

            if (session == null)
                return IsAjaxOrJsonRequest() ? NotFound(new { ok = false, error = "Ride session not found." }) : RedirectToAction(nameof(Discover));

            var isHost = session.HostUserId == user.Id;
            var myPart = isHost ? null : session.Participants.FirstOrDefault(p => p.PassengerUserId == user.Id && p.Status == "Accepted");

            if (!isHost && myPart == null)
                return Forbid();

            if (session.Status is "Cancelled" or "Expired" or "Completed")
            {
                var closedMsg = $"Cannot confirm booking on a {session.Status.ToLowerInvariant()} ride session.";
                if (IsAjaxOrJsonRequest()) return BadRequest(new { ok = false, error = closedMsg });
                TempData["ToastMessage"] = closedMsg;
                return RedirectAfterRideAction(id, returnTo);
            }

            var alreadyBooked = isHost ? session.HostBooked : myPart!.HasBooked;
            if (alreadyBooked)
            {
                var dupMsg = "You have already confirmed your TNVS ride booking.";
                if (IsAjaxOrJsonRequest()) return Json(new { ok = true, alreadyConfirmed = true, message = dupMsg });
                TempData["ToastMessage"] = dupMsg;
                return RedirectAfterRideAction(id, returnTo);
            }

            var now = DateTime.UtcNow;
            if (isHost)
            {
                session.HostBooked = true;
                session.HostBookedAt = now;
            }
            else
            {
                myPart!.HasBooked = true;
                myPart.BookedAt = now;
            }

            var cleanRef = string.IsNullOrWhiteSpace(bookingReference) ? null : DbStringHelper.Truncate(bookingReference.Trim(), 50);
            if (!string.IsNullOrWhiteSpace(cleanRef))
            {
                session.BookingReferenceCode = cleanRef;
            }

            if (session.Status is "Open" or "Matched")
            {
                session.Status = "BookingConfirmed";
            }

            var refSuffix = !string.IsNullOrWhiteSpace(cleanRef) ? $" (Note: {cleanRef})" : "";
            var sysText = $"{user.FullName} confirmed: I've Booked My Ride{refSuffix}.";
            var chatMsg = new ChatMessage
            {
                RideSessionId = session.Id,
                SenderUserId = user.Id,
                IsSystem = true,
                Content = DbStringHelper.Truncate(sysText, 1000)
            };
            _db.ChatMessages.Add(chatMsg);
            await _db.SaveChangesAsync();

            await _hub.Clients.Group("discover-lobby").SendAsync("PartyListUpdated");
            await _hub.Clients.Group($"ride-{session.Id}").SendAsync("ReceiveMessage", new
            {
                id = chatMsg.Id,
                senderUserId = user.Id,
                senderName = user.FullName,
                initials = GetInitials(user.FullName),
                avatarUrl = AvatarHelper.CleanUrl(user.AvatarUrl),
                isSystem = true,
                content = sysText,
                sentAt = chatMsg.SentAt,
                timeLabel = WayferTimeHelper.FormatShortTime(chatMsg.SentAt)
            });
            await BroadcastRideMembersAndStatusAsync(session.Id);

            if (IsAjaxOrJsonRequest())
            {
                return Json(new
                {
                    ok = true,
                    rideSessionId = session.Id,
                    status = session.Status,
                    statusDisplay = WayferTimeHelper.MapRideStage(session.Status, 1 + session.Participants.Count(p => p.Status == "Accepted"), session.SeaterTier).DisplayLabel,
                    userBooked = true,
                    bookingReference = session.BookingReferenceCode,
                    message = "TNVS booking confirmation saved!"
                });
            }

            TempData["ToastMessage"] = "Booking confirmed! Your group can now see your TNVS booking status.";
            return RedirectAfterRideAction(id, returnTo);
        }
        finally
        {
            MatchmakingLock.Release();
        }
    }

    /// <summary>
    /// PART 3B: Individual Boarding Confirmation ("I've Boarded").
    /// Updates ONLY the calling participant's boarding status; session transitions to Boarded only when all confirmed members have boarded.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ConfirmBoarding(int id, string? returnTo = null)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Unauthorized();

        await MatchmakingLock.WaitAsync();
        try
        {
            var session = await _db.RideSessions
                .Include(r => r.HostUser)
                .Include(r => r.Participants).ThenInclude(p => p.PassengerUser)
                .FirstOrDefaultAsync(r => r.Id == id);

            if (session == null)
                return IsAjaxOrJsonRequest() ? NotFound(new { ok = false, error = "Ride session not found." }) : RedirectToAction(nameof(Discover));

            var isHost = session.HostUserId == user.Id;
            var acceptedParts = session.Participants.Where(p => p.Status == "Accepted").ToList();
            var myPart = isHost ? null : acceptedParts.FirstOrDefault(p => p.PassengerUserId == user.Id);

            if (!isHost && myPart == null)
                return Forbid();

            if (session.Status is "Cancelled" or "Expired" or "Completed")
            {
                var closedMsg = $"Cannot confirm boarding on a {session.Status.ToLowerInvariant()} ride session.";
                if (IsAjaxOrJsonRequest()) return BadRequest(new { ok = false, error = closedMsg });
                TempData["ToastMessage"] = closedMsg;
                return RedirectAfterRideAction(id, returnTo);
            }

            var anyBookingConfirmed = session.HostBooked || acceptedParts.Any(p => p.HasBooked) || session.Status is "BookingConfirmed" or "Boarded";
            if (!anyBookingConfirmed)
            {
                const string needBookMsg = "Please confirm 'I've Booked My Ride' before marking yourself as boarded.";
                if (IsAjaxOrJsonRequest()) return BadRequest(new { ok = false, error = needBookMsg });
                TempData["ToastMessage"] = needBookMsg;
                return RedirectAfterRideAction(id, returnTo);
            }

            var alreadyBoarded = isHost ? session.HostBoarded : myPart!.HasBoarded;
            if (alreadyBoarded)
            {
                const string dupMsg = "You have already confirmed that you boarded the ride.";
                if (IsAjaxOrJsonRequest()) return Json(new { ok = true, alreadyConfirmed = true, message = dupMsg });
                TempData["ToastMessage"] = dupMsg;
                return RedirectAfterRideAction(id, returnTo);
            }

            var now = DateTime.UtcNow;
            if (isHost)
            {
                session.HostBoarded = true;
                session.HostBoardedAt = now;
            }
            else
            {
                myPart!.HasBoarded = true;
                myPart.BoardedAt = now;
            }

            var totalConfirmed = 1 + acceptedParts.Count;
            var boardedCount = (session.HostBoarded ? 1 : 0) + acceptedParts.Count(p => p.HasBoarded);

            // Do NOT mark the entire group as boarded until every confirmed participant has individually boarded
            if (boardedCount >= totalConfirmed)
            {
                session.Status = "Boarded";
            }
            else if (session.Status is "Open" or "Matched")
            {
                session.Status = "BookingConfirmed";
            }

            var sysText = $"{user.FullName} has boarded the TNVS ride ({boardedCount}/{totalConfirmed} boarded).";
            var chatMsg = new ChatMessage
            {
                RideSessionId = session.Id,
                SenderUserId = user.Id,
                IsSystem = true,
                Content = DbStringHelper.Truncate(sysText, 1000)
            };
            _db.ChatMessages.Add(chatMsg);
            await _db.SaveChangesAsync();

            await _hub.Clients.Group($"ride-{session.Id}").SendAsync("ReceiveMessage", new
            {
                id = chatMsg.Id,
                senderUserId = user.Id,
                senderName = user.FullName,
                initials = GetInitials(user.FullName),
                avatarUrl = AvatarHelper.CleanUrl(user.AvatarUrl),
                isSystem = true,
                content = sysText,
                sentAt = chatMsg.SentAt,
                timeLabel = WayferTimeHelper.FormatShortTime(chatMsg.SentAt)
            });
            await BroadcastRideMembersAndStatusAsync(session.Id);

            if (IsAjaxOrJsonRequest())
            {
                return Json(new
                {
                    ok = true,
                    rideSessionId = session.Id,
                    status = session.Status,
                    statusDisplay = WayferTimeHelper.MapRideStage(session.Status, totalConfirmed, session.SeaterTier).DisplayLabel,
                    userBoarded = true,
                    boardedCount,
                    totalConfirmed,
                    message = $"Boarding confirmed ({boardedCount}/{totalConfirmed} boarded)!"
                });
            }

            TempData["ToastMessage"] = $"Boarding confirmed! ({boardedCount}/{totalConfirmed} participants boarded)";
            return RedirectAfterRideAction(id, returnTo);
        }
        finally
        {
            MatchmakingLock.Release();
        }
    }

    private IActionResult RedirectAfterRideAction(int rideId, string? returnTo)
    {
        if (string.Equals(returnTo, "chat", StringComparison.OrdinalIgnoreCase))
            return RedirectToAction("Chat", "Messages", new { id = $"ride-{rideId}" });
        return RedirectToAction(nameof(MyParty), new { id = rideId });
    }

    private async Task BroadcastRideMembersAndStatusAsync(int rideId)
    {
        var refreshed = await _db.RideSessions
            .Include(r => r.HostUser)
            .Include(r => r.Participants).ThenInclude(p => p.PassengerUser)
            .FirstOrDefaultAsync(r => r.Id == rideId);
        if (refreshed == null) return;

        var acceptedParts = refreshed.Participants.Where(p => p.Status == "Accepted").ToList();
        var totalConfirmed = 1 + acceptedParts.Count;
        var bookedCount = (refreshed.HostBooked ? 1 : 0) + acceptedParts.Count(p => p.HasBooked);
        var boardedCount = (refreshed.HostBoarded ? 1 : 0) + acceptedParts.Count(p => p.HasBoarded);
        var (statusDisplay, stageIdx) = WayferTimeHelper.MapRideStage(refreshed.Status, totalConfirmed, refreshed.SeaterTier);

        var members = BuildConfirmedMemberItems(refreshed);
        var membersPayload = members.Select(m => new
        {
            userId = m.UserId,
            fullName = m.FullName,
            firstName = m.FirstName,
            initials = m.Initials,
            avatarUrl = m.AvatarUrl,
            seat = m.Seat,
            isHost = m.IsHost,
            hasBooked = m.HasBooked,
            bookedAtLabel = m.BookedAtLabel,
            hasBoarded = m.HasBoarded,
            boardedAtLabel = m.BoardedAtLabel,
            avatarBg = m.AvatarBg
        }).ToList();

        await _hub.Clients.Group($"ride-{rideId}").SendAsync("MembersUpdated", new
        {
            members = membersPayload,
            membersHeader = string.Join(", ", members.Select(m => m.FirstName).Distinct())
        });

        await _hub.Clients.Group($"ride-{rideId}").SendAsync("RideStatusUpdated", new
        {
            rideSessionId = refreshed.Id,
            status = refreshed.Status,
            statusDisplay,
            stageIndex = stageIdx,
            bookedCount,
            boardedCount,
            totalConfirmed,
            bookingReference = refreshed.BookingReferenceCode,
            departureTimeUtc = WayferTimeHelper.ToIsoUtc(refreshed.DepartureTime),
            departureLabel = WayferTimeHelper.FormatDepartureLabel(refreshed.DepartureTime, refreshed.BookingUrgency, refreshed.Status),
            members = membersPayload
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> LeaveParty(int id)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return RedirectToAction("Login", "Account");

        var part = await _db.MatchParticipants
            .FirstOrDefaultAsync(p => p.RideSessionId == id && p.PassengerUserId == user.Id && p.Status != "Rejected");

        if (part != null)
        {
            var session = await _db.RideSessions.FirstOrDefaultAsync(r => r.Id == id);
            var partyCodeTag = session != null ? $"Code {session.PartyCode}" : $"Party #{id}";
            var hadDeduction = await _db.WalletTransactions.AnyAsync(t =>
                t.UserId == user.Id && t.Type == "RideSplit" && t.ChannelOrNote.Contains(partyCodeTag));
            var alreadyRefunded = await _db.WalletTransactions.AnyAsync(t =>
                t.UserId == user.Id && t.Type == "TopUp" && t.Title == "Ride Split Refund" && t.ChannelOrNote == $"Left Party #{id}");

            if (hadDeduction && !alreadyRefunded && string.Equals(part.PaymentMethod, "Wallet", StringComparison.OrdinalIgnoreCase) && part.SplitAmount > 0)
            {
                user.WalletBalance += part.SplitAmount;
                _db.WalletTransactions.Add(new WalletTransaction
                {
                    UserId = user.Id,
                    Type = "TopUp",
                    Title = "Ride Split Refund",
                    ChannelOrNote = DbStringHelper.Truncate($"Left Party #{id}", 160),
                    ReferenceCode = $"WF-REF-{Random.Shared.Next(1000, 9999)}",
                    Amount = part.SplitAmount,
                    BalanceAfter = user.WalletBalance
                });
            }

            _db.MatchParticipants.Remove(part);
            if (session != null && session.Status == "Matched")
            {
                session.Status = "Open";
            }

            var leaveMsg = new ChatMessage
            {
                RideSessionId = id,
                SenderUserId = user.Id,
                IsSystem = true,
                Content = $"{user.FullName} left the party."
            };
            _db.ChatMessages.Add(leaveMsg);
            await _db.SaveChangesAsync();

            await _hub.Clients.Group("discover-lobby").SendAsync("PartyListUpdated");
            await _hub.Clients.Group($"ride-{id}").SendAsync("PartyListUpdated");
            await BroadcastRideMembersAndStatusAsync(id);
            TempData["ToastMessage"] = "You left the ride party.";
        }

        return RedirectToAction(nameof(Discover));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CloseParty(int id, string status = "Completed")
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return RedirectToAction("Login", "Account");

        var session = await _db.RideSessions
            .Include(r => r.Participants)
            .FirstOrDefaultAsync(r => r.Id == id && r.HostUserId == user.Id);
        if (session != null)
        {
            session.Status = status == "Cancelled" ? "Cancelled" : "Completed";
            var sysContent = session.Status == "Cancelled"
                ? "The host has cancelled the party."
                : "Ride marked as Completed. Thank you for riding with Wayfer!";

            var sysMsg = new ChatMessage
            {
                RideSessionId = session.Id,
                SenderUserId = user.Id,
                IsSystem = true,
                Content = sysContent
            };
            _db.ChatMessages.Add(sysMsg);
            await _db.SaveChangesAsync();

            await _hub.Clients.Group("discover-lobby").SendAsync("PartyListUpdated");
            if (session.Status == "Cancelled")
            {
                await _hub.Clients.Group($"ride-{session.Id}").SendAsync("PartyCancelled", new
                {
                    rideSessionId = session.Id,
                    message = sysContent
                });
            }
            else
            {
                await BroadcastRideMembersAndStatusAsync(session.Id);
            }

            await _hub.Clients.Group($"ride-{session.Id}").SendAsync("ReceiveMessage", new
            {
                id = sysMsg.Id,
                senderUserId = user.Id,
                senderName = user.FullName,
                initials = GetInitials(user.FullName),
                isSystem = true,
                content = sysContent,
                sentAt = sysMsg.SentAt,
                timeLabel = WayferTimeHelper.FormatShortTime(sysMsg.SentAt)
            });

            TempData["ToastMessage"] = session.Status == "Cancelled"
                ? "Party cancelled. Members have been notified."
                : "Ride session marked as Completed!";
        }

        return RedirectToAction(status == "Cancelled" ? nameof(Discover) : nameof(Activity));
    }

    [HttpGet]
    public async Task<IActionResult> Create()
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return RedirectToAction("Login", "Account");

        await CleanupExpiredSessionsAsync();

        var existingActive = await GetUserActiveSessionAsync(user.Id);
        if (existingActive != null)
        {
            TempData["ToastMessage"] = $"You already have an active ride session ({existingActive.PartyCode}). Leave or finish it before creating a new one.";
            return RedirectToAction(nameof(MyParty), new { id = existingActive.Id });
        }

        ViewBag.CurrentLocation = user.Location;
        ViewBag.PickupLat = user.PickupLat;
        ViewBag.PickupLng = user.PickupLng;
        ViewBag.DestLat = user.DestLat;
        ViewBag.DestLng = user.DestLng;

        var straightKm = FareCalculator.CalculateHaversineKm(user.PickupLat, user.PickupLng, user.DestLat, user.DestLng);
        var roadKm = FareCalculator.EstimateRoadDistanceKm(straightKm);
        ViewBag.Fare4 = FareCalculator.CalculateGrabFare(roadKm, null, 4);
        ViewBag.Fare6 = FareCalculator.CalculateGrabFare(roadKm, null, 6);

        var uniquePasscode = await GenerateUniquePartyCodeAsync();
        var room = new ActivePartyRoom
        {
            Origin = "",
            OriginLat = user.PickupLat,
            OriginLng = user.PickupLng,
            Destination = "",
            DestLat = user.DestLat,
            DestLng = user.DestLng,
            Passcode = uniquePasscode
        };
        return View(room);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(
        string origin,
        string destination,
        int seaterTier,
        string chosenSeat,
        string passcode,
        int luggageCount,
        string preference,
        string notes,
        string bookingUrgency = "Urgent",
        DateTime? scheduledDeparture = null,
        string? scheduledDepartureIso = null,
        int? clientTzOffsetMinutes = null,
        bool requiresHostApproval = false,
        double? originLat = null,
        double? originLng = null,
        double? destLat = null,
        double? destLng = null,
        double? distanceKm = null,
        double? durationMins = null,
        decimal? actualFare = null)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return RedirectToAction("Login", "Account");

        if (string.IsNullOrWhiteSpace(origin) || string.IsNullOrWhiteSpace(destination))
        {
            if (IsAjaxOrJsonRequest())
                return BadRequest(new { ok = false, error = "Please enter a valid pickup spot and destination point." });
            TempData["ToastMessage"] = "Please enter a valid pickup spot and destination point.";
            return RedirectToAction(nameof(Create));
        }

        if (!FareCalculator.IsSupportedVehicleTier(seaterTier))
        {
            if (IsAjaxOrJsonRequest())
                return BadRequest(new { ok = false, error = "Unsupported vehicle type. Only 4-Seater and 6-Seater are allowed." });
            TempData["ToastMessage"] = "Unsupported vehicle type. Only 4-Seater and 6-Seater options are allowed.";
            return RedirectToAction(nameof(Create));
        }

        var tier = seaterTier == 6 ? 6 : 4;
        var isUpcoming = string.Equals(bookingUrgency, "Upcoming", StringComparison.OrdinalIgnoreCase);
        DateTime depTimeUtc;
        if (isUpcoming)
        {
            var (validDep, parsedUtc, depError) = WayferTimeHelper.TryParseScheduledDepartureUtc(
                scheduledDepartureIso, scheduledDeparture, clientTzOffsetMinutes);
            if (!validDep)
            {
                if (IsAjaxOrJsonRequest())
                    return BadRequest(new { ok = false, error = depError });
                TempData["ToastMessage"] = depError ?? "Please choose a valid future departure time.";
                return RedirectToAction(nameof(Create));
            }
            depTimeUtc = parsedUtc;
        }
        else
        {
            depTimeUtc = DateTime.UtcNow.AddMinutes(10);
        }

        await MatchmakingLock.WaitAsync();
        try
        {
            await CleanupExpiredSessionsAsync();

            var existingActive = await GetUserActiveSessionAsync(user.Id);
            if (existingActive != null)
            {
                TempData["ToastMessage"] = $"You already have an active ride session ({existingActive.PartyCode}).";
                return RedirectToAction(nameof(MyParty), new { id = existingActive.Id });
            }

            var cleanOrigin = origin.Trim();
            var cleanDest = destination.Trim();
            var cleanSeat = string.IsNullOrWhiteSpace(chosenSeat) ? "L2" : chosenSeat.Trim().ToUpperInvariant();
            // Preserve the exact system-generated passcode shown on Step 1/3 if unused, otherwise generate unique
            var cleanCode = await GenerateUniquePartyCodeAsync(passcode);

            var oLat = originLat ?? user.PickupLat;
            var oLng = originLng ?? user.PickupLng;
            var dLat = destLat ?? user.DestLat;
            var dLng = destLng ?? user.DestLng;

            var straightKm = FareCalculator.CalculateHaversineKm(oLat, oLng, dLat, dLng);
            var roadKm = distanceKm.HasValue && distanceKm.Value > 0
                ? Math.Round(distanceKm.Value, 2)
                : FareCalculator.EstimateRoadDistanceKm(straightKm);

            var fare = FareCalculator.CalculateGrabFare(roadKm, durationMins, tier);
            var finalTotalFare = (actualFare.HasValue && actualFare.Value > 0)
                ? Math.Round(actualFare.Value, 2)
                : fare.EstimatedTotal;

            user.Location = DbStringHelper.Truncate(cleanOrigin, 160);
            user.PickupLat = oLat;
            user.PickupLng = oLng;
            user.Destination = DbStringHelper.Truncate(cleanDest, 160);
            user.DestLat = dLat;
            user.DestLng = dLng;
            user.SearchRadiusKm = fare.RecommendedRadiusKm;
            await _userManager.UpdateAsync(user);

            var session = new RideSession
            {
                HostUserId = user.Id,
                OriginHub = DbStringHelper.Truncate(cleanOrigin, 150),
                DestinationHub = DbStringHelper.Truncate(cleanDest, 150),
                PickupLatitude = oLat,
                PickupLongitude = oLng,
                DropoffLatitude = dLat,
                DropoffLongitude = dLng,
                DepartureTime = depTimeUtc,
                BookingUrgency = isUpcoming ? "Upcoming" : "Urgent",
                RequiresHostApproval = requiresHostApproval,
                MaxSeats = tier,
                SeaterTier = tier,
                EstimatedTotalFare = finalTotalFare,
                RideProvider = "GrabCar",
                Status = "Open",
                PartyCode = DbStringHelper.Truncate(cleanCode, 12),
                BoardingPin = Random.Shared.Next(1000, 9999).ToString(),
                GenderFilter = DbStringHelper.Truncate(string.IsNullOrWhiteSpace(preference) ? "Anyone" : preference, 30),
                HostSeat = DbStringHelper.Truncate(cleanSeat, 10),
                LuggageCount = Math.Clamp(luggageCount, 0, 6),
                Notes = string.IsNullOrWhiteSpace(notes) ? null : DbStringHelper.Truncate(notes, 250)
            };

            _db.RideSessions.Add(session);
            await _db.SaveChangesAsync();

            _db.ChatMessages.Add(new ChatMessage
            {
                RideSessionId = session.Id,
                SenderUserId = user.Id,
                IsSystem = true,
                Content = $"{user.FullName} created party {cleanCode} ({tier}-Seater GrabCar • Departing {WayferTimeHelper.FormatDepartureLabel(depTimeUtc, session.BookingUrgency)})."
            });
            await _db.SaveChangesAsync();

            await _hub.Clients.Group("discover-lobby").SendAsync("PartyListUpdated");

            TempData["ToastMessage"] = $"Party {cleanCode} created! Share code {cleanCode} or wait for nearby Wayfriends.";
            return RedirectToAction(nameof(MyParty), new { id = session.Id });
        }
        finally
        {
            MatchmakingLock.Release();
        }
    }

    public async Task<IActionResult> MyParty(int? id = null)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return RedirectToAction("Login", "Account");

        await CleanupExpiredSessionsAsync();

        var session = id.HasValue
            ? await _db.RideSessions
                .Include(r => r.HostUser)
                .Include(r => r.Participants).ThenInclude(p => p.PassengerUser)
                .FirstOrDefaultAsync(r => r.Id == id.Value &&
                    (r.HostUserId == user.Id || r.Participants.Any(p => p.PassengerUserId == user.Id && p.Status != "Rejected")))
            : await _db.RideSessions
                .Include(r => r.HostUser)
                .Include(r => r.Participants).ThenInclude(p => p.PassengerUser)
                .Where(r => ActiveRideStatuses.Contains(r.Status) &&
                            (r.HostUserId == user.Id || r.Participants.Any(p => p.PassengerUserId == user.Id && p.Status != "Rejected")))
                .OrderByDescending(r => r.CreatedAt)
                .FirstOrDefaultAsync();

        if (session == null)
        {
            ViewBag.NearbyPins = new List<RidePartyItem>();
            ViewBag.RadiusKm = user.SearchRadiusKm;
            ViewBag.FareEstimate = null;
            ViewBag.IsHost = false;
            return View(new ActivePartyRoom { HasActiveParty = false });
        }

        var isHost = session.HostUserId == user.Id;
        var myPart = isHost ? null : session.Participants.FirstOrDefault(p => p.PassengerUserId == user.Id && p.Status != "Rejected");
        var confirmedMembers = BuildConfirmedMemberItems(session);
        var acceptedParts = session.Participants.Where(p => p.Status == "Accepted").ToList();
        var bookedCount = (session.HostBooked ? 1 : 0) + acceptedParts.Count(p => p.HasBooked);
        var boardedCount = (session.HostBoarded ? 1 : 0) + acceptedParts.Count(p => p.HasBoarded);
        var (statusDisplay, stageIdx) = WayferTimeHelper.MapRideStage(session.Status, confirmedMembers.Count, session.SeaterTier);

        var distToPickupKm = FareCalculator.CalculateHaversineKm(user.PickupLat, user.PickupLng, session.PickupLatitude, session.PickupLongitude);
        var (proxMins, proxLabel) = WayferTimeHelper.CalculateProximity(distToPickupKm, isHost);

        var room = new ActivePartyRoom
        {
            Id = session.Id,
            HasActiveParty = true,
            IsHost = isHost,
            HostName = session.HostUser?.FullName ?? "Wayfriend",
            Origin = session.OriginHub,
            OriginLat = session.PickupLatitude,
            OriginLng = session.PickupLongitude,
            Destination = session.DestinationHub,
            DestLat = session.DropoffLatitude,
            DestLng = session.DropoffLongitude,
            SeaterTier = session.SeaterTier,
            MaxPassengers = session.MaxSeats,
            OccupiedSeats = confirmedMembers.Count,
            ChosenSeat = isHost ? session.HostSeat : (myPart?.ChosenSeat ?? "R2"),
            Passcode = session.PartyCode,
            BoardingPin = session.BoardingPin,
            BookingReferenceCode = session.BookingReferenceCode,
            RideProvider = session.RideProvider,
            Status = session.Status,
            RideStatusDisplay = statusDisplay,
            RideStageIndex = stageIdx,
            BookingUrgency = session.BookingUrgency,
            DepartureLabel = WayferTimeHelper.FormatDepartureLabel(session.DepartureTime, session.BookingUrgency, session.Status),
            DepartureTimeUtc = WayferTimeHelper.ToIsoUtc(session.DepartureTime),
            ProximityMinutes = proxMins,
            ProximityLabel = proxLabel,
            RequiresHostApproval = session.RequiresHostApproval,
            CreatedAtUtc = WayferTimeHelper.EnsureUtc(session.CreatedAt),
            LuggageCount = session.LuggageCount,
            Preference = session.GenderFilter ?? "Anyone",
            Notes = session.Notes ?? "",
            CurrentUserHasBooked = isHost ? session.HostBooked : (myPart?.HasBooked == true),
            CurrentUserHasBoarded = isHost ? session.HostBoarded : (myPart?.HasBoarded == true),
            BookedCount = bookedCount,
            BoardedCount = boardedCount,
            ConfirmedMembers = confirmedMembers,
            Requests = session.Participants.Select(p => new JoinRequestItem
            {
                Id = p.Id,
                UserId = p.PassengerUserId,
                Name = p.PassengerUser?.FullName ?? "Wayfriend",
                Initials = GetInitials(p.PassengerUser?.FullName),
                AvatarUrl = AvatarHelper.CleanUrl(p.PassengerUser?.AvatarUrl),
                Mbti = p.PassengerUser?.Mbti ?? "ENFP",
                ChosenSeat = p.ChosenSeat,
                PaymentMethod = p.PaymentMethod,
                Status = p.Status
            }).ToList()
        };

        var straightKm = FareCalculator.CalculateHaversineKm(room.OriginLat, room.OriginLng, room.DestLat, room.DestLng);
        var roadKm = FareCalculator.EstimateRoadDistanceKm(straightKm);
        var fare = FareCalculator.CalculateGrabFare(roadKm, null, room.SeaterTier);
        room.DistanceKm = fare.DistanceKm;
        room.EstimatedDurationMins = fare.DurationMinutes;
        room.EstimatedFare = session.EstimatedTotalFare > 0 ? session.EstimatedTotalFare : fare.EstimatedTotal;
        room.PeakHighFare = Math.Round(room.EstimatedFare * 1.28m, 0);
        room.SplitFare = Math.Ceiling(room.EstimatedFare / Math.Max(1, room.SeaterTier));
        room.SplitFareHigh = Math.Ceiling(room.PeakHighFare / Math.Max(1, room.SeaterTier));

        var nearby = await BuildLivePartiesAsync(user, user.SearchRadiusKm, null);

        ViewBag.NearbyPins = nearby.Take(8).ToList();
        ViewBag.RadiusKm = user.SearchRadiusKm;
        ViewBag.FareEstimate = fare;
        ViewBag.IsHost = room.IsHost;
        ViewBag.IsPendingApproval = !isHost && myPart?.Status == "Pending";
        return View(room);
    }

    private static List<PartyMemberItem> BuildConfirmedMemberItems(RideSession session)
    {
        var hostName = session.HostUser?.FullName ?? "Wayfriend";
        var confirmedMembers = new List<PartyMemberItem>
        {
            new PartyMemberItem
            {
                UserId = session.HostUserId,
                FullName = hostName,
                FirstName = hostName.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "Host",
                Initials = GetInitials(hostName),
                AvatarUrl = AvatarHelper.CleanUrl(session.HostUser?.AvatarUrl),
                Destination = session.DestinationHub,
                Mbti = session.HostUser?.Mbti ?? "",
                Gender = session.HostUser?.Gender ?? "",
                GenderPreference = string.IsNullOrWhiteSpace(session.GenderFilter) ? (session.HostUser?.GenderPreference ?? "Anyone") : session.GenderFilter,
                Seat = session.HostSeat,
                IsHost = true,
                HasBooked = session.HostBooked,
                BookedAtLabel = session.HostBookedAt.HasValue ? WayferTimeHelper.FormatShortTime(session.HostBookedAt.Value) : null,
                HasBoarded = session.HostBoarded,
                BoardedAtLabel = session.HostBoardedAt.HasValue ? WayferTimeHelper.FormatShortTime(session.HostBoardedAt.Value) : null,
                AvatarBg = "#521908"
            }
        };

        var avatarColors = new[] { "#CA7B42", "#823919", "#D93848", "#9B5A32", "#6E5B4E" };
        var colorIdx = 0;
        foreach (var p in session.Participants.Where(p => p.Status == "Accepted"))
        {
            var pName = p.PassengerUser?.FullName ?? "Wayfriend";
            confirmedMembers.Add(new PartyMemberItem
            {
                UserId = p.PassengerUserId,
                FullName = pName,
                FirstName = pName.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "Wayfriend",
                Initials = GetInitials(pName),
                AvatarUrl = AvatarHelper.CleanUrl(p.PassengerUser?.AvatarUrl),
                Destination = p.PassengerUser?.Destination ?? session.DestinationHub,
                Mbti = p.PassengerUser?.Mbti ?? "",
                Gender = p.PassengerUser?.Gender ?? "",
                GenderPreference = p.PassengerUser?.GenderPreference ?? "Anyone",
                Seat = p.ChosenSeat,
                IsHost = false,
                HasBooked = p.HasBooked,
                BookedAtLabel = p.BookedAt.HasValue ? WayferTimeHelper.FormatShortTime(p.BookedAt.Value) : null,
                HasBoarded = p.HasBoarded,
                BoardedAtLabel = p.BoardedAt.HasValue ? WayferTimeHelper.FormatShortTime(p.BoardedAt.Value) : null,
                AvatarBg = avatarColors[colorIdx++ % avatarColors.Length]
            });
        }

        return confirmedMembers;
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> HandleRequest(int requestId, string decision)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return RedirectToAction("Login", "Account");

        await MatchmakingLock.WaitAsync();
        try
        {
            var participant = await _db.MatchParticipants
                .Include(p => p.PassengerUser)
                .Include(p => p.RideSession).ThenInclude(r => r!.HostUser)
                .Include(p => p.RideSession).ThenInclude(r => r!.Participants).ThenInclude(mp => mp.PassengerUser)
                .FirstOrDefaultAsync(p => p.Id == requestId);

            if (participant != null && participant.RideSession != null && participant.RideSession.HostUserId == user.Id)
            {
                var session = participant.RideSession;
                var totalAcceptedBefore = 1 + session.Participants.Count(p => p.Status == "Accepted");

                if (decision == "Accept" && totalAcceptedBefore >= session.SeaterTier)
                {
                    TempData["ToastMessage"] = "This party is already at full seat capacity.";
                    return RedirectToAction(nameof(MyParty), new { id = participant.RideSessionId });
                }

                participant.Status = decision == "Accept" ? "Accepted" : "Rejected";
                await _db.SaveChangesAsync();

                var matchCompletedNow = false;
                if (participant.Status == "Accepted")
                {
                    var totalAccepted = 1 + session.Participants.Count(p => p.Status == "Accepted");
                    if (totalAccepted >= session.SeaterTier && session.Status == "Open")
                    {
                        await CompleteMatchAndGenerateChatAsync(session);
                        TempData["MatchJustCompleted"] = "true";
                        matchCompletedNow = true;
                    }
                }

                await _hub.Clients.Group("discover-lobby").SendAsync("PartyListUpdated");
                if (!matchCompletedNow)
                {
                    await _hub.Clients.Group($"ride-{session.Id}").SendAsync("PartyListUpdated");
                }
                await BroadcastRideMembersAndStatusAsync(session.Id);

                TempData["ToastMessage"] = $"{participant.PassengerUser?.FullName ?? "Wayfriend"} {participant.Status.ToLowerInvariant()}.";
                return RedirectToAction(nameof(MyParty), new { id = participant.RideSessionId });
            }
            return RedirectToAction(nameof(MyParty));
        }
        finally
        {
            MatchmakingLock.Release();
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdatePartySettings(
        int id,
        string preference,
        int maxPassengers,
        string notes,
        bool requiresHostApproval = false,
        string? bookingUrgency = null,
        DateTime? scheduledDeparture = null,
        string? scheduledDepartureIso = null,
        int? clientTzOffsetMinutes = null)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return RedirectToAction("Login", "Account");

        if (!FareCalculator.IsSupportedVehicleTier(maxPassengers))
        {
            if (IsAjaxOrJsonRequest())
                return BadRequest(new { ok = false, error = "Unsupported vehicle type. Only 4-Seater and 6-Seater are allowed." });
            TempData["ToastMessage"] = "Unsupported vehicle type. Only 4-Seater and 6-Seater options are allowed.";
            return RedirectToAction(nameof(MyParty), new { id });
        }

        var session = await _db.RideSessions
            .Include(r => r.Participants)
            .FirstOrDefaultAsync(r => r.Id == id && r.HostUserId == user.Id);

        if (session != null)
        {
            var currentOccupied = 1 + session.Participants.Count(p => p.Status == "Accepted");
            var newTier = maxPassengers == 6 ? 6 : 4;
            if (newTier < currentOccupied)
            {
                TempData["ToastMessage"] = $"Cannot switch to {newTier}-Seater while {currentOccupied} riders are already in the party.";
                return RedirectToAction(nameof(MyParty), new { id });
            }

            var departureChanged = false;
            if (!string.IsNullOrWhiteSpace(bookingUrgency))
            {
                var isUpcoming = string.Equals(bookingUrgency, "Upcoming", StringComparison.OrdinalIgnoreCase);
                if (isUpcoming)
                {
                    if (!string.IsNullOrWhiteSpace(scheduledDepartureIso) || scheduledDeparture.HasValue)
                    {
                        var (validDep, parsedUtc, depError) = WayferTimeHelper.TryParseScheduledDepartureUtc(
                            scheduledDepartureIso, scheduledDeparture, clientTzOffsetMinutes);
                        if (!validDep)
                        {
                            TempData["ToastMessage"] = depError ?? "Please select a valid future departure time.";
                            return RedirectToAction(nameof(MyParty), new { id });
                        }
                        if (Math.Abs((parsedUtc - WayferTimeHelper.EnsureUtc(session.DepartureTime)).TotalSeconds) > 30 ||
                            session.BookingUrgency != "Upcoming")
                        {
                            session.DepartureTime = parsedUtc;
                            session.BookingUrgency = "Upcoming";
                            departureChanged = true;
                        }
                    }
                }
                else if (session.BookingUrgency != "Urgent")
                {
                    session.BookingUrgency = "Urgent";
                    session.DepartureTime = DateTime.UtcNow.AddMinutes(10);
                    departureChanged = true;
                }
            }

            session.GenderFilter = string.IsNullOrWhiteSpace(preference) ? "Anyone" : DbStringHelper.Truncate(preference.Trim(), 30);
            session.SeaterTier = newTier;
            session.MaxSeats = newTier;
            session.Notes = string.IsNullOrWhiteSpace(notes) ? null : DbStringHelper.Truncate(notes.Trim(), 250);
            session.RequiresHostApproval = requiresHostApproval;

            if (departureChanged)
            {
                var depMsg = new ChatMessage
                {
                    RideSessionId = session.Id,
                    SenderUserId = user.Id,
                    IsSystem = true,
                    Content = $"Host updated departure schedule: {WayferTimeHelper.FormatDepartureLabel(session.DepartureTime, session.BookingUrgency)}."
                };
                _db.ChatMessages.Add(depMsg);
            }

            await _db.SaveChangesAsync();
            await _hub.Clients.Group("discover-lobby").SendAsync("PartyListUpdated");
            await _hub.Clients.Group($"ride-{id}").SendAsync("PartyListUpdated");
            await BroadcastRideMembersAndStatusAsync(id);
        }

        TempData["ToastMessage"] = "Party settings updated.";
        return RedirectToAction(nameof(MyParty), new { id });
    }

    public async Task<IActionResult> Activity()
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return RedirectToAction("Login", "Account");

        await CleanupExpiredSessionsAsync();

        var sessions = await _db.RideSessions
            .Include(r => r.HostUser)
            .Include(r => r.Participants)
            .Where(r => r.HostUserId == user.Id || r.Participants.Any(p => p.PassengerUserId == user.Id && p.Status != "Rejected"))
            .OrderByDescending(r => r.CreatedAt)
            .ToListAsync();

        var activities = sessions.Select(s =>
        {
            var myPart = s.Participants.FirstOrDefault(p => p.PassengerUserId == user.Id);
            var isHost = s.HostUserId == user.Id;
            var acceptedCount = 1 + s.Participants.Count(p => p.Status == "Accepted");
            var split = myPart?.SplitAmount ?? Math.Ceiling(s.EstimatedTotalFare / Math.Max(1, s.SeaterTier));
            var (stageLabel, _) = WayferTimeHelper.MapRideStage(s.Status, acceptedCount, s.SeaterTier);
            var myBooked = isHost ? s.HostBooked : (myPart?.HasBooked == true);
            var myBoarded = isHost ? s.HostBoarded : (myPart?.HasBoarded == true);

            return new RideActivityItem
            {
                Id = s.Id,
                Origin = s.OriginHub,
                Destination = s.DestinationHub,
                Title = $"{s.OriginHub} → {s.DestinationHub}",
                VehicleLabel = isHost
                    ? $"{s.SeaterTier}-Seater GrabCar • Hosting (Seat {s.HostSeat})"
                    : $"{s.SeaterTier}-Seater GrabCar • Joined {s.HostUser?.FullName} (Seat {myPart?.ChosenSeat ?? "R2"})",
                DateLabel = WayferTimeHelper.FormatDateAndTime(s.CreatedAt),
                DepartureLabel = WayferTimeHelper.FormatDepartureLabel(s.DepartureTime, s.BookingUrgency, s.Status),
                DepartureTimeUtc = WayferTimeHelper.ToIsoUtc(s.DepartureTime),
                Status = s.Status == "Open" ? (isHost ? "Searching" : (myPart?.Status == "Pending" ? "Pending" : "Searching")) : stageLabel,
                RideStatusDisplay = stageLabel,
                HasBooked = myBooked,
                HasBoarded = myBoarded,
                SplitAmount = split,
                PartyCode = s.PartyCode,
                BoardingPin = s.BoardingPin,
                ThreadId = $"ride-{s.Id}"
            };
        }).ToList();

        return View(activities);
    }

    private async Task ApplyRouteToUserAsync(
        ApplicationUser user,
        string? pickup,
        double? pickupLat,
        double? pickupLng,
        string? destination,
        double? destLat,
        double? destLng,
        double? radiusKm)
    {
        var changed = false;
        if (!string.IsNullOrWhiteSpace(pickup))
        {
            user.Location = DbStringHelper.Truncate(pickup, 160);
            changed = true;
        }
        if (pickupLat.HasValue && pickupLng.HasValue)
        {
            user.PickupLat = pickupLat.Value;
            user.PickupLng = pickupLng.Value;
            changed = true;
        }
        if (!string.IsNullOrWhiteSpace(destination))
        {
            user.Destination = DbStringHelper.Truncate(destination, 160);
            changed = true;
        }
        if (destLat.HasValue && destLng.HasValue)
        {
            user.DestLat = destLat.Value;
            user.DestLng = destLng.Value;
            changed = true;
        }
        if (radiusKm.HasValue && radiusKm.Value >= 0.5)
        {
            user.SearchRadiusKm = Math.Clamp(Math.Round(radiusKm.Value, 1), 0.5, 25.0);
            changed = true;
        }

        if (changed)
            await _userManager.UpdateAsync(user);
    }

    private async Task<List<RidePartyItem>> BuildLivePartiesAsync(ApplicationUser user, double radiusKm, string? q)
    {
        var nowOffset = DateTimeOffset.UtcNow;
        var dbRides = await _db.RideSessions
            .Include(r => r.HostUser)
            .Include(r => r.Participants).ThenInclude(p => p.PassengerUser)
            .Where(r => r.Status == "Open" &&
                        (r.HostUser == null || !r.HostUser.LockoutEnd.HasValue || r.HostUser.LockoutEnd.Value <= nowOffset))
            .OrderByDescending(r => r.CreatedAt)
            .ToListAsync();

        var list = dbRides.Select(r =>
        {
            var distKm = FareCalculator.CalculateHaversineKm(user.PickupLat, user.PickupLng, r.PickupLatitude, r.PickupLongitude);
            var meters = (int)Math.Max(0, Math.Round(distKm * 1000.0));
            var taken = new List<string> { r.HostSeat };
            taken.AddRange(r.Participants.Where(p => p.Status != "Rejected").Select(p => p.ChosenSeat));

            var seatsLeft = Math.Max(0, r.SeaterTier - taken.Count);
            if (seatsLeft <= 0)
                return (RidePartyItem?)null;

            var hostName = r.HostUser?.FullName ?? "Wayfriend";
            var initials = GetInitials(hostName);
            var isHost = r.HostUserId == user.Id;
            var isJoined = isHost || r.Participants.Any(p => p.PassengerUserId == user.Id && p.Status != "Rejected");

            var members = new List<PartyMemberItem>
            {
                new PartyMemberItem
                {
                    UserId = r.HostUserId,
                    FullName = hostName,
                    FirstName = hostName.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "Host",
                    Initials = initials,
                    AvatarUrl = AvatarHelper.CleanUrl(r.HostUser?.AvatarUrl),
                    Destination = r.DestinationHub,
                    Mbti = r.HostUser?.Mbti ?? "",
                    Gender = r.HostUser?.Gender ?? "",
                    GenderPreference = string.IsNullOrWhiteSpace(r.GenderFilter) ? (r.HostUser?.GenderPreference ?? "Anyone") : r.GenderFilter,
                    Seat = r.HostSeat,
                    IsHost = true,
                    HasBooked = r.HostBooked,
                    HasBoarded = r.HostBoarded,
                    AvatarBg = "#521908"
                }
            };
            var memberColors = new[] { "#CA7B42", "#823919", "#D93848", "#9B5A32", "#6E5B4E" };
            var idx = 0;
            foreach (var p in r.Participants.Where(p => p.Status != "Rejected"))
            {
                var pName = p.PassengerUser?.FullName ?? "Wayfriend";
                members.Add(new PartyMemberItem
                {
                    UserId = p.PassengerUserId,
                    FullName = pName,
                    FirstName = pName.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "Wayfriend",
                    Initials = GetInitials(pName),
                    AvatarUrl = AvatarHelper.CleanUrl(p.PassengerUser?.AvatarUrl),
                    Destination = p.PassengerUser?.Destination ?? r.DestinationHub,
                    Mbti = p.PassengerUser?.Mbti ?? "",
                    Gender = p.PassengerUser?.Gender ?? "",
                    GenderPreference = p.PassengerUser?.GenderPreference ?? "Anyone",
                    Seat = p.ChosenSeat,
                    IsHost = false,
                    HasBooked = p.HasBooked,
                    HasBoarded = p.HasBoarded,
                    AvatarBg = memberColors[idx++ % memberColors.Length]
                });
            }

            var splitFare = Math.Ceiling(r.EstimatedTotalFare / Math.Max(1, r.SeaterTier));
            var peakHigh = Math.Round(r.EstimatedTotalFare * 1.28m, 0);
            var splitFareHigh = Math.Ceiling(peakHigh / Math.Max(1, r.SeaterTier));
            var currentOccupied = Math.Max(1, taken.Count);
            var currentSplitFare = Math.Ceiling(r.EstimatedTotalFare / currentOccupied);
            var isUpcoming = string.Equals(r.BookingUrgency, "Upcoming", StringComparison.OrdinalIgnoreCase);
            var inRadius = distKm <= radiusKm || isHost;
            var (isCompatible, incompatReason) = isHost ? (true, null) : CheckCompatibility(user, r);
            var (proxMins, proxLabel) = WayferTimeHelper.CalculateProximity(distKm, isHost);

            var matchScore = FareCalculator.CalculateRouteMatchScore(
                user.PickupLat, user.PickupLng, user.DestLat, user.DestLng,
                r.PickupLatitude, r.PickupLongitude, r.DropoffLatitude, r.DropoffLongitude,
                radiusKm);

            return new RidePartyItem
            {
                Id = r.Id,
                HostId = r.HostUserId,
                HostName = hostName,
                HostInitials = string.IsNullOrWhiteSpace(initials) ? "WF" : initials,
                HostAvatarUrl = AvatarHelper.CleanUrl(r.HostUser?.AvatarUrl),
                HostMbti = r.HostUser?.Mbti ?? "",
                Origin = r.OriginHub,
                OriginLat = r.PickupLatitude,
                OriginLng = r.PickupLongitude,
                Destination = r.DestinationHub,
                DestLat = r.DropoffLatitude,
                DestLng = r.DropoffLongitude,
                VehicleLabel = $"{r.SeaterTier}-Seater GrabCar",
                SeaterTier = r.SeaterTier == 6 ? 6 : 4,
                OccupiedSeats = taken.Count,
                DistanceLabel = isHost
                    ? "YOUR HOSTED PARTY"
                    : (meters < 1000 ? $"{meters}m away • {proxLabel}" : $"{distKm:0.0} km away • {proxLabel}"),
                DistanceMeters = meters,
                ProximityMinutes = proxMins,
                ProximityLabel = proxLabel,
                MatchScore = matchScore,
                BadgeText = isHost ? "HOSTING" : (isUpcoming ? "UPCOMING" : "URGENT"),
                IsUrgent = !isUpcoming || isHost,
                SeatsAvailable = seatsLeft,
                EstimatedFare = r.EstimatedTotalFare,
                PeakHighFare = peakHigh,
                SplitFare = splitFare,
                SplitFareHigh = splitFareHigh,
                CurrentSplitFare = currentSplitFare,
                DepartureLabel = WayferTimeHelper.FormatDepartureLabel(r.DepartureTime, r.BookingUrgency, r.Status),
                DepartureTimeUtc = WayferTimeHelper.ToIsoUtc(r.DepartureTime),
                BookingUrgency = isUpcoming ? "Upcoming" : "Urgent",
                RequiresHostApproval = r.RequiresHostApproval,
                InRadius = inRadius,
                IsCompatible = isCompatible,
                IncompatibilityReason = incompatReason,
                PartyCode = r.PartyCode,
                TakenSeats = taken,
                Members = members,
                Preference = r.GenderFilter ?? (r.StudentsOnly ? "Students only" : "Anyone"),
                Notes = string.IsNullOrWhiteSpace(r.Notes) ? "Meet at pinned pickup spot." : r.Notes,
                Joined = isJoined,
                IsHost = isHost
            };
        }).Where(x => x != null).Select(x => x!).AsEnumerable();

        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            list = list.Where(p =>
                p.HostName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                p.Destination.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                p.Origin.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                p.PartyCode.Contains(term, StringComparison.OrdinalIgnoreCase));
        }

        // Respect user's saved matching preference in discovery
        var userPref = (user.GenderPreference ?? "Anyone").Trim();
        if (string.Equals(userPref, "Same sex as you", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(user.Gender))
        {
            list = list.Where(p => p.IsHost || p.Joined ||
                p.Members.Any(m => m.IsHost && string.Equals(m.Gender, user.Gender, StringComparison.OrdinalIgnoreCase)));
        }
        else if (string.Equals(userPref, "Same age as you", StringComparison.OrdinalIgnoreCase) && user.Age > 0)
        {
            var myBracket = GetAgeBracket(user.Age.Value);
            var hostAges = dbRides.ToDictionary(r => r.Id, r => r.HostUser?.Age);
            list = list.Where(p =>
            {
                if (p.IsHost || p.Joined) return true;
                if (!hostAges.TryGetValue(p.Id, out var hAge) || !hAge.HasValue || hAge.Value <= 0) return true;
                var hostBracket = GetAgeBracket(hAge.Value);
                return Math.Abs(myBracket.Index - hostBracket.Index) <= 1;
            });
        }

        return list
            .OrderBy(p => p.DistanceMeters <= radiusKm * 1000.0 ? 0 : 1)
            .ThenByDescending(p => p.MatchScore)
            .ThenBy(p => p.DistanceMeters)
            .ToList();
    }

    private async Task CompleteMatchAndGenerateChatAsync(RideSession session)
    {
        if (session.Status == "Matched") return;
        session.Status = "Matched";

        var loaded = await _db.RideSessions
            .Include(r => r.HostUser)
            .Include(r => r.Participants).ThenInclude(p => p.PassengerUser)
            .FirstOrDefaultAsync(r => r.Id == session.Id);

        var hostName = loaded?.HostUser?.FullName ?? "Host";
        var memberNames = new List<string> { hostName };
        if (loaded != null)
        {
            memberNames.AddRange(loaded.Participants
                .Where(p => p.Status == "Accepted")
                .Select(p => p.PassengerUser?.FullName ?? "Wayfriend"));
        }

        var count = memberNames.Count;
        var summary = $"Wayfriends matched! ({count}/{session.SeaterTier}) — {string.Join(", ", memberNames.Distinct())} are ready in group chat.";

        _db.ChatMessages.Add(new ChatMessage
        {
            RideSessionId = session.Id,
            SenderUserId = session.HostUserId,
            IsSystem = true,
            Content = summary
        });
        await _db.SaveChangesAsync();

        await _hub.Clients.Group($"ride-{session.Id}").SendAsync("MatchCompleted", new
        {
            rideSessionId = session.Id,
            occupiedSeats = count,
            seaterTier = session.SeaterTier,
            chatUrl = $"/Messages/Chat?id=ride-{session.Id}"
        });
    }

    private static (int Index, string Label) GetAgeBracket(int age) => age switch
    {
        <= 17 => (0, "13-17"),
        <= 25 => (1, "18-25"),
        <= 40 => (2, "26-40"),
        _ => (3, "41+")
    };

    private static (bool Compatible, string? Reason) CheckCompatibility(ApplicationUser user, RideSession session)
    {
        var pref = (session.GenderFilter ?? "Anyone").Trim();
        if (string.Equals(pref, "Same sex as you", StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrWhiteSpace(session.HostUser?.Gender) &&
            !string.Equals(user.Gender, session.HostUser.Gender, StringComparison.OrdinalIgnoreCase))
        {
            return (false, "Same-gender preference");
        }
        if (string.Equals(pref, "Same age as you", StringComparison.OrdinalIgnoreCase) &&
            session.HostUser?.Age > 0 && user.Age > 0)
        {
            var userBracket = GetAgeBracket(user.Age.Value);
            var hostBracket = GetAgeBracket(session.HostUser.Age.Value);
            if (userBracket.Index != hostBracket.Index)
            {
                return (false, $"Age bracket ({hostBracket.Label})");
            }
        }
        return (true, null);
    }

    private bool IsAjaxOrJsonRequest() =>
        Request.Headers.XRequestedWith == "XMLHttpRequest" ||
        Request.Headers.Accept.Any(a => a != null && a.Contains("application/json", StringComparison.OrdinalIgnoreCase));

    private static string GetInitials(string? fullName)
    {
        if (string.IsNullOrWhiteSpace(fullName)) return "WF";
        var initials = string.Join("", fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(w => w[0])).ToUpperInvariant();
        return string.IsNullOrWhiteSpace(initials) ? "WF" : initials;
    }

    [HttpGet]
    public IActionResult NotificationsPage() => View("Notifications");

    [HttpGet]
    public async Task<IActionResult> Notifications()
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Unauthorized();

        var items = new List<object>();

        // Proximity & Departure Countdown Notifications for Active Ride
        var activeRide = await GetUserActiveSessionAsync(user.Id);
        if (activeRide != null && activeRide.Status is "Open" or "Matched" or "BookingConfirmed")
        {
            var depUtc = WayferTimeHelper.EnsureUtc(activeRide.DepartureTime);
            var minsLeft = (depUtc - DateTime.UtcNow).TotalMinutes;
            if (minsLeft is >= -5 and <= 15)
            {
                var isHost = activeRide.HostUserId == user.Id;
                var distKm = FareCalculator.CalculateHaversineKm(user.PickupLat, user.PickupLng, activeRide.PickupLatitude, activeRide.PickupLongitude);
                var (_, proxLabel) = WayferTimeHelper.CalculateProximity(distKm, isHost);
                var depAlert = minsLeft <= 1
                    ? $"Departing now from {activeRide.OriginHub} ({proxLabel})"
                    : $"Departing in {Math.Max(1, (int)Math.Round(minsLeft))} min • {proxLabel}";

                items.Add(new
                {
                    type = "departure",
                    title = $"Upcoming Departure • {activeRide.PartyCode}",
                    subtitle = depAlert,
                    url = $"/Rides/MyParty?id={activeRide.Id}",
                    time = WayferTimeHelper.FormatShortTime(depUtc)
                });
            }
        }

        var pendingOnMine = await _db.MatchParticipants
            .Include(p => p.PassengerUser)
            .Include(p => p.RideSession)
            .Where(p => p.RideSession != null && p.RideSession.HostUserId == user.Id &&
                        p.RideSession.Status == "Open" && p.Status == "Pending")
            .OrderByDescending(p => p.JoinedAt)
            .Take(10)
            .ToListAsync();

        foreach (var p in pendingOnMine)
        {
            items.Add(new
            {
                type = "approval",
                title = $"{p.PassengerUser?.FullName ?? "Wayfriend"} wants to join",
                subtitle = $"Seat {p.ChosenSeat} • {p.RideSession?.DestinationHub}",
                url = $"/Rides/MyParty?id={p.RideSessionId}",
                time = WayferTimeHelper.FormatShortTime(p.JoinedAt)
            });
        }

        var myJoined = await _db.MatchParticipants
            .Include(p => p.RideSession).ThenInclude(r => r!.HostUser)
            .Where(p => p.PassengerUserId == user.Id && p.JoinedAt >= DateTime.UtcNow.AddHours(-12))
            .OrderByDescending(p => p.JoinedAt)
            .Take(6)
            .ToListAsync();

        foreach (var j in myJoined)
        {
            if (j.RideSession == null) continue;
            var msg = j.RideSession.Status switch
            {
                "Cancelled" => "The host has cancelled the party.",
                "BookingConfirmed" => "TNVS booking confirmed! Prepare to board.",
                "Boarded" => "All Wayfriends have boarded the TNVS ride.",
                "Matched" => "Wayfriends matched! Group chat is ready.",
                _ => j.Status == "Accepted" ? "Host approved your join request!" : "Waiting for host approval..."
            };
            items.Add(new
            {
                type = j.RideSession.Status == "Cancelled" ? "cancelled" : "status",
                title = $"{j.RideSession.HostUser?.FullName ?? "Party"} • {j.RideSession.DestinationHub}",
                subtitle = msg,
                url = j.RideSession.Status is "Matched" or "BookingConfirmed" or "Boarded"
                    ? $"/Messages/Chat?id=ride-{j.RideSessionId}"
                    : $"/Rides/MyParty?id={j.RideSessionId}",
                time = WayferTimeHelper.FormatShortTime(j.JoinedAt)
            });
        }

        return Json(new { count = items.Count, items });
    }

    public sealed class RouteUpdateRequest
    {
        public string? Pickup { get; set; }
        public double? PickupLat { get; set; }
        public double? PickupLng { get; set; }
        public string? Destination { get; set; }
        public double? DestLat { get; set; }
        public double? DestLng { get; set; }
        public double? RadiusKm { get; set; }
        public double? DistanceKm { get; set; }
        public double? DurationMinutes { get; set; }
    }
}
