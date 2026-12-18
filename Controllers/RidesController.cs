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
    private readonly ApplicationDbContext _db;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IHubContext<RideHub> _hub;

    public RidesController(ApplicationDbContext db, UserManager<ApplicationUser> userManager, IHubContext<RideHub> hub)
    {
        _db = db;
        _userManager = userManager;
        _hub = hub;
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

        ViewBag.SearchQuery = q ?? "";
        ViewBag.Pickup = pickup ?? "";
        ViewBag.PickupLat = user.PickupLat;
        ViewBag.PickupLng = user.PickupLng;
        ViewBag.Destination = destination ?? "";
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

        if (Request.Headers.XRequestedWith == "XMLHttpRequest" ||
            Request.Headers.Accept.Any(a => a != null && a.Contains("application/json")))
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
            serverNowUtc = DateTime.UtcNow.ToString("O"),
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
                departureUtc = p.DepartureUtc,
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
                    seat = m.Seat,
                    isHost = m.IsHost,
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

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> JoinParty(int id, string? seat = null, string? paymentMethod = "Wallet",
        bool instant = false, double? fromLat = null, double? fromLng = null)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return RedirectToAction("Login", "Account");

        // Instant Match: the rider's live position becomes their pickup so the radius check below uses it.
        // On a failed instant join, send them back to Instant Match (which re-runs the search).
        IActionResult FailBack(string message, int? selectedId = null)
        {
            TempData["ToastMessage"] = message;
            return instant
                ? RedirectToAction(nameof(Discover), new { mode = "instant", retry = 1 })
                : RedirectToAction(nameof(Discover), new { selectedId });
        }

        if (instant && fromLat is >= -90 and <= 90 && fromLng is >= -180 and <= 180)
        {
            user.PickupLat = fromLat.Value;
            user.PickupLng = fromLng.Value;
            await _userManager.UpdateAsync(user);
        }

        var session = await _db.RideSessions
            .Include(r => r.HostUser)
            .Include(r => r.Participants)
            .FirstOrDefaultAsync(r => r.Id == id);

        if (session == null || session.Status == "Cancelled" || session.Status == "Completed")
        {
            return FailBack("This ride party is no longer open.");
        }

        if (session.HostUserId == user.Id)
        {
            TempData["ToastMessage"] = "You are hosting this party!";
            return RedirectToAction(nameof(MyParty), new { id = session.Id });
        }

        var existing = session.Participants.FirstOrDefault(p => p.PassengerUserId == user.Id && p.Status != "Rejected");
        if (existing != null)
        {
            TempData["ToastMessage"] = $"You are already in {session.HostUser?.FullName ?? "this"}'s party!";
            return RedirectToAction(nameof(MyParty), new { id = session.Id });
        }

        var activeCount = 1 + session.Participants.Count(p => p.Status != "Rejected");
        if (activeCount >= session.SeaterTier)
        {
            return FailBack(instant
                ? "Someone just grabbed the last seat. Finding you another match..."
                : "This party is already full.", id);
        }

        var distKm = FareCalculator.CalculateHaversineKm(user.PickupLat, user.PickupLng, session.PickupLatitude, session.PickupLongitude);
        var activeRadius = user.SearchRadiusKm >= 0.5 ? user.SearchRadiusKm : 1.8;
        if (distKm > activeRadius)
        {
            return FailBack($"Your pickup point is outside the {activeRadius:0.0} km radius.", id);
        }

        var (compatible, incompatReason) = CheckCompatibility(user, session);
        if (!compatible)
        {
            return FailBack($"Cannot join: {incompatReason ?? "Incompatible preference"}.", id);
        }

        var splitFare = Math.Ceiling(session.EstimatedTotalFare / Math.Max(1, session.SeaterTier));
        var payMethod = string.Equals(paymentMethod, "Cash", StringComparison.OrdinalIgnoreCase) ? "Cash" : "Wallet";

        // Joining a party does not deduct from the user's wallet balance.
        // Wallet deductions only occur when an explicit, authorized payment transaction is initiated.

        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { session.HostSeat };
        foreach (var p in session.Participants.Where(p => p.Status != "Rejected"))
            taken.Add(p.ChosenSeat);

        var allSeats = session.SeaterTier == 6
            ? new[] { "L1", "L2", "M1", "R1", "L3", "R2" }
            : new[] { "L1", "L2", "M1", "R2" };
        var chosenSeat = !string.IsNullOrWhiteSpace(seat) && !taken.Contains(seat)
            ? seat.Trim()
            : allSeats.FirstOrDefault(s => !taken.Contains(s)) ?? "R2";

        var initialStatus = session.RequiresHostApproval ? "Pending" : "Accepted";

        _db.MatchParticipants.Add(new MatchParticipant
        {
            RideSessionId = session.Id,
            PassengerUserId = user.Id,
            SplitAmount = splitFare,
            Status = initialStatus,
            ChosenSeat = DbStringHelper.Truncate(chosenSeat, 10),
            PaymentMethod = payMethod
        });

        _db.ChatMessages.Add(new ChatMessage
        {
            RideSessionId = session.Id,
            SenderUserId = user.Id,
            IsSystem = true,
            Content = DbStringHelper.Truncate(initialStatus == "Pending"
                ? $"{user.FullName} requested to join the party (Seat {chosenSeat})."
                : $"{user.FullName} entered the chat.", 1000)
        });

        await _db.SaveChangesAsync();

        var totalAccepted = 1 + await _db.MatchParticipants.CountAsync(p => p.RideSessionId == session.Id && p.Status == "Accepted");
        if (initialStatus == "Accepted" && totalAccepted >= session.SeaterTier && session.Status == "Open")
        {
            await CompleteMatchAndGenerateChatAsync(session);
            TempData["MatchJustCompleted"] = "true";
        }

        await _hub.Clients.Group("discover-lobby").SendAsync("PartyListUpdated");
        await _hub.Clients.Group($"ride-{session.Id}").SendAsync("PartyListUpdated");
        await _hub.Clients.Group($"ride-{session.Id}").SendAsync("ReceiveMessage", new
        {
            senderUserId = user.Id,
            senderName = user.FullName,
            initials = GetInitials(user.FullName),
            avatarUrl = AvatarHelper.CleanUrl(user.AvatarUrl),
            isSystem = true,
            content = initialStatus == "Pending"
                ? $"{user.FullName} requested to join the party (Seat {chosenSeat})."
                : $"{user.FullName} entered the chat.",
            sentAt = DateTime.UtcNow,
            timeLabel = DateTime.Now.ToString("h:mm tt")
        });
        if (initialStatus == "Accepted")
        {
            var refreshed = await _db.RideSessions
                .Include(r => r.HostUser)
                .Include(r => r.Participants).ThenInclude(p => p.PassengerUser)
                .FirstOrDefaultAsync(r => r.Id == session.Id);
            if (refreshed != null)
            {
                var members = new List<object>
                {
                    new { userId = refreshed.HostUserId, fullName = refreshed.HostUser?.FullName ?? "Host", firstName = AvatarHelper.FirstName(refreshed.HostUser?.FullName), initials = GetInitials(refreshed.HostUser?.FullName), avatarUrl = AvatarHelper.CleanUrl(refreshed.HostUser?.AvatarUrl), seat = refreshed.HostSeat, isHost = true }
                };
                foreach (var p in refreshed.Participants.Where(p => p.Status != "Rejected"))
                {
                    members.Add(new { userId = p.PassengerUserId, fullName = p.PassengerUser?.FullName ?? "Wayfriend", firstName = AvatarHelper.FirstName(p.PassengerUser?.FullName), initials = GetInitials(p.PassengerUser?.FullName), avatarUrl = AvatarHelper.CleanUrl(p.PassengerUser?.AvatarUrl), seat = p.ChosenSeat, isHost = false });
                }
                await _hub.Clients.Group($"ride-{session.Id}").SendAsync("MembersUpdated", new { members });
            }
        }

        TempData["ToastMessage"] = initialStatus == "Pending"
            ? $"Request sent to {session.HostUser?.FullName}! Waiting for host approval."
            : $"Joined {session.HostUser?.FullName}'s party (Seat {chosenSeat}) • Est. share ₱{splitFare:0} ({payMethod}).";

        return RedirectToAction(nameof(MyParty), new { id = session.Id });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> JoinByCode(string partyCode)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return RedirectToAction("Login", "Account");

        var code = (partyCode ?? string.Empty).Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(code))
        {
            TempData["ToastMessage"] = "Please enter a Journey Code.";
            return RedirectToAction(nameof(Discover));
        }

        var session = await _db.RideSessions
            .Include(r => r.HostUser)
            .Include(r => r.Participants)
            .FirstOrDefaultAsync(r => r.PartyCode == code && r.Status == "Open");

        if (session == null)
        {
            TempData["ToastMessage"] = $"No open party found for code {code}.";
            return RedirectToAction(nameof(Discover));
        }

        if (session.HostUserId == user.Id || session.Participants.Any(p => p.PassengerUserId == user.Id && p.Status != "Rejected"))
        {
            return RedirectToAction("Chat", "Messages", new { id = $"ride-{session.Id}" });
        }

        var activeCount = 1 + session.Participants.Count(p => p.Status != "Rejected");
        if (activeCount >= session.SeaterTier)
        {
            TempData["ToastMessage"] = "This party is already full.";
            return RedirectToAction(nameof(Discover));
        }

        var allSeats = session.SeaterTier == 6
            ? new[] { "L1", "L2", "M1", "R1", "L3", "R2" }
            : new[] { "L1", "L2", "M1", "R2" };
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { session.HostSeat };
        foreach (var p in session.Participants.Where(p => p.Status != "Rejected")) taken.Add(p.ChosenSeat);
        var seat = allSeats.FirstOrDefault(s => !taken.Contains(s)) ?? "R2";

        var splitFare = Math.Ceiling(session.EstimatedTotalFare / Math.Max(1, session.SeaterTier));
        _db.MatchParticipants.Add(new MatchParticipant
        {
            RideSessionId = session.Id,
            PassengerUserId = user.Id,
            SplitAmount = splitFare,
            Status = "Accepted",
            ChosenSeat = seat,
            PaymentMethod = "Cash"
        });
        _db.ChatMessages.Add(new ChatMessage
        {
            RideSessionId = session.Id,
            SenderUserId = user.Id,
            IsSystem = true,
            Content = $"{user.FullName} entered the chat via Journey Code."
        });
        await _db.SaveChangesAsync();

        var totalAccepted = 1 + await _db.MatchParticipants.CountAsync(p => p.RideSessionId == session.Id && p.Status == "Accepted");
        if (totalAccepted >= session.SeaterTier)
        {
            await CompleteMatchAndGenerateChatAsync(session);
        }

        await _hub.Clients.Group("discover-lobby").SendAsync("PartyListUpdated");
        TempData["ToastMessage"] = $"Joined party {code}! Welcome to the chat.";
        return RedirectToAction("Chat", "Messages", new { id = $"ride-{session.Id}" });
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
            var session = await _db.RideSessions.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id);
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
            _db.ChatMessages.Add(new ChatMessage
            {
                RideSessionId = id,
                SenderUserId = user.Id,
                Content = $"{user.FullName} left the party."
            });
            await _db.SaveChangesAsync();
            await _hub.Clients.Group("discover-lobby").SendAsync("PartyListUpdated");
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
            if (session.Status == "Cancelled")
            {
                _db.ChatMessages.Add(new ChatMessage
                {
                    RideSessionId = session.Id,
                    SenderUserId = user.Id,
                    IsSystem = true,
                    Content = "The host has cancelled the party."
                });
            }
            await _db.SaveChangesAsync();
            await _hub.Clients.Group("discover-lobby").SendAsync("PartyListUpdated");
            if (session.Status == "Cancelled")
            {
                await _hub.Clients.Group($"ride-{session.Id}").SendAsync("PartyCancelled", new
                {
                    rideSessionId = session.Id,
                    message = "The host has cancelled the party."
                });
                await _hub.Clients.Group($"ride-{session.Id}").SendAsync("ReceiveMessage", new
                {
                    senderUserId = user.Id,
                    senderName = user.FullName,
                    initials = GetInitials(user.FullName),
                    content = "The host has cancelled the party.",
                    sentAt = DateTime.UtcNow,
                    timeLabel = DateTime.Now.ToString("h:mm tt")
                });
            }
            TempData["ToastMessage"] = session.Status == "Cancelled"
                ? "Party deleted. Members have been notified."
                : "Ride party marked as Completed.";
        }

        return RedirectToAction(status == "Cancelled" ? nameof(Discover) : nameof(Activity));
    }

    [HttpGet]
    public async Task<IActionResult> Create()
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return RedirectToAction("Login", "Account");

        var existingActive = await _db.RideSessions.FirstOrDefaultAsync(r =>
            r.HostUserId == user.Id && (r.Status == "Open" || r.Status == "Matched"));
        if (existingActive != null)
        {
            TempData["ToastMessage"] = "You already have an active party. Delete or cancel it before creating a new one.";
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

        var room = new ActivePartyRoom
        {
            Origin = "",
            OriginLat = user.PickupLat,
            OriginLng = user.PickupLng,
            Destination = "",
            DestLat = user.DestLat,
            DestLng = user.DestLng,
            Passcode = $"WF{Random.Shared.Next(100000, 999999)}"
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
            TempData["ToastMessage"] = "Please enter a valid pickup spot and destination point.";
            return RedirectToAction(nameof(Create));
        }

        var tier = seaterTier == 6 ? 6 : 4;
        var existingHostParty = await _db.RideSessions.FirstOrDefaultAsync(r =>
            r.HostUserId == user.Id && (r.Status == "Open" || r.Status == "Matched"));
        if (existingHostParty != null)
        {
            TempData["ToastMessage"] = "You already have an active party. Cancel it before hosting another.";
            return RedirectToAction(nameof(MyParty), new { id = existingHostParty.Id });
        }
        var cleanOrigin = origin.Trim();
        var cleanDest = destination.Trim();
        var cleanSeat = string.IsNullOrWhiteSpace(chosenSeat) ? "L2" : chosenSeat.Trim();
        // System-generated passcode (cannot be edited by user)
        var cleanCode = $"WF{Random.Shared.Next(100000, 999999)}";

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

        var isUpcoming = string.Equals(bookingUrgency, "Upcoming", StringComparison.OrdinalIgnoreCase);
        var depTime = isUpcoming && scheduledDeparture.HasValue
            ? DateTime.SpecifyKind(scheduledDeparture.Value, DateTimeKind.Local).ToUniversalTime()
            : DateTime.UtcNow.AddMinutes(10);

        var session = new RideSession
        {
            HostUserId = user.Id,
            OriginHub = DbStringHelper.Truncate(cleanOrigin, 150),
            DestinationHub = DbStringHelper.Truncate(cleanDest, 150),
            PickupLatitude = oLat,
            PickupLongitude = oLng,
            DropoffLatitude = dLat,
            DropoffLongitude = dLng,
            DepartureTime = depTime,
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
            Content = $"{user.FullName} created the party ({tier}-seater GrabCar)."
        });
        await _db.SaveChangesAsync();

        await _hub.Clients.Group("discover-lobby").SendAsync("PartyListUpdated");

        TempData["ToastMessage"] = $"Live Room {cleanCode} created! Est. ₱{fare.SplitFare:0}/pax";
        return RedirectToAction(nameof(MyParty), new { id = session.Id });
    }

    public async Task<IActionResult> MyParty(int? id = null)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return RedirectToAction("Login", "Account");

        var session = id.HasValue
            ? await _db.RideSessions
                .Include(r => r.HostUser)
                .Include(r => r.Participants).ThenInclude(p => p.PassengerUser)
                .FirstOrDefaultAsync(r => r.Id == id.Value)
            : await _db.RideSessions
                .Include(r => r.HostUser)
                .Include(r => r.Participants).ThenInclude(p => p.PassengerUser)
                .Where(r => (r.Status == "Open" || r.Status == "Matched") &&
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

        var hostProx = RideProximity.ForHost(session);
        var confirmedMembers = new List<PartyMemberItem>
        {
            new PartyMemberItem
            {
                Lat = hostProx.Lat, Lng = hostProx.Lng, HasLiveLocation = hostProx.HasLiveLocation,
                DistanceMeters = hostProx.DistanceMeters, EtaMinutes = hostProx.EtaMinutes, EtaSeconds = hostProx.EtaSeconds, Arrived = hostProx.Arrived,
                UserId = session.HostUserId,
                FullName = session.HostUser?.FullName ?? "Wayfriend",
                FirstName = (session.HostUser?.FullName ?? "Wayfriend").Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "Host",
                Initials = GetInitials(session.HostUser?.FullName),
                AvatarUrl = AvatarHelper.CleanUrl(session.HostUser?.AvatarUrl),
                Destination = session.DestinationHub,
                Mbti = session.HostUser?.Mbti ?? "ENFP",
                Seat = session.HostSeat,
                IsHost = true,
                AvatarBg = "#521908"
            }
        };

        var avatarColors = new[] { "#CA7B42", "#823919", "#D93848", "#9B5A32", "#6E5B4E" };
        var colorIdx = 0;
        foreach (var p in session.Participants.Where(p => p.Status == "Accepted"))
        {
            var pName = p.PassengerUser?.FullName ?? "Wayfriend";
            var prox = RideProximity.ForParticipant(p, session);
            confirmedMembers.Add(new PartyMemberItem
            {
                Lat = prox.Lat, Lng = prox.Lng, HasLiveLocation = prox.HasLiveLocation,
                DistanceMeters = prox.DistanceMeters, EtaMinutes = prox.EtaMinutes, EtaSeconds = prox.EtaSeconds, Arrived = prox.Arrived,
                UserId = p.PassengerUserId,
                FullName = pName,
                FirstName = pName.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "Wayfriend",
                Initials = GetInitials(pName),
                AvatarUrl = AvatarHelper.CleanUrl(p.PassengerUser?.AvatarUrl),
                Destination = p.PassengerUser?.Destination ?? session.DestinationHub,
                Mbti = p.PassengerUser?.Mbti ?? "ENFP",
                Seat = p.ChosenSeat,
                IsHost = false,
                AvatarBg = avatarColors[colorIdx++ % avatarColors.Length]
            });
        }

        var room = new ActivePartyRoom
        {
            Id = session.Id,
            HasActiveParty = true,
            IsHost = session.HostUserId == user.Id,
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
            ChosenSeat = session.HostUserId == user.Id
                ? session.HostSeat
                : (session.Participants.FirstOrDefault(p => p.PassengerUserId == user.Id)?.ChosenSeat ?? "R2"),
            Passcode = session.PartyCode,
            Status = session.Status,
            BookingUrgency = session.BookingUrgency,
            DepartureLabel = session.BookingUrgency == "Upcoming"
                ? session.DepartureTime.ToLocalTime().ToString("MMM d • h:mm tt")
                : "Leaving now",
            DepartureUtc = RideProximity.ToUtcIso(session.DepartureTime),
            ServerNowUtc = DateTime.UtcNow.ToString("O"),
            CurrentUserId = user.Id,
            RequiresHostApproval = session.RequiresHostApproval,
            CreatedAtUtc = DateTime.SpecifyKind(session.CreatedAt, DateTimeKind.Utc),
            LuggageCount = session.LuggageCount,
            Preference = session.GenderFilter ?? "Anyone",
            Notes = session.Notes ?? "",
            ConfirmedMembers = confirmedMembers,
            Requests = session.Participants.Select(p => new JoinRequestItem
            {
                Id = p.Id,
                UserId = p.PassengerUserId,
                Name = p.PassengerUser?.FullName ?? "Wayfriend",
                Initials = string.Join("", (p.PassengerUser?.FullName ?? "WF").Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(w => w[0])).ToUpperInvariant(),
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
        return View(room);
    }

    // ---------------------------------------------------------------------
    // INSTANT MATCH
    // ---------------------------------------------------------------------
    private const double InstantDefaultRadiusKm = 2.0;
    private const double InstantDestinationMatchKm = 3.0;
    // Fallback when a user has no saved pickup and GPS is unavailable: PUP Sta. Mesa, Manila.
    private const double DefaultPickupLat = 14.5995;
    private const double DefaultPickupLng = 121.0114;

    private static bool ValidCoord(double? lat, double? lng)
        => lat.HasValue && lng.HasValue && lat.Value is >= -90 and <= 90 && lng.Value is >= -180 and <= 180
           && !(lat.Value == 0 && lng.Value == 0);

    private async Task<RideSession?> FindActivePartyAsync(string userId)
        => await _db.RideSessions
            .Where(r => (r.Status == "Open" || r.Status == "Matched") &&
                        (r.HostUserId == userId ||
                         r.Participants.Any(p => p.PassengerUserId == userId && p.Status != "Rejected")))
            .OrderByDescending(r => r.CreatedAt)
            .FirstOrDefaultAsync();

    /// <summary>
    /// One-click proximity matchmaking. Deterministic scoring, no external APIs.
    /// POST /Rides/InstantMatch (form-encoded: lat, lng, destLat?, destLng?, radiusKm?)
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> InstantMatch(double? lat, double? lng, double? destLat = null, double? destLng = null, double? radiusKm = null)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Unauthorized();

        // Edge case: already in an active party -> send them there instead of matching again.
        var active = await FindActivePartyAsync(user.Id);
        if (active != null)
        {
            return Json(new
            {
                status = "already_in_party",
                partyId = active.Id,
                isHost = active.HostUserId == user.Id,
                url = Url.Action(nameof(MyParty), "Rides", new { id = active.Id }),
                message = "You're already in an active party."
            });
        }

        // Position: request -> saved profile pickup -> PUP Manila default.
        var usedFallbackPosition = !ValidCoord(lat, lng);
        var uLat = usedFallbackPosition ? (ValidCoord(user.PickupLat, user.PickupLng) ? user.PickupLat : DefaultPickupLat) : lat!.Value;
        var uLng = usedFallbackPosition ? (ValidCoord(user.PickupLat, user.PickupLng) ? user.PickupLng : DefaultPickupLng) : lng!.Value;

        // Destination: request -> saved profile destination (if one is actually saved) -> none.
        double? dLat = null, dLng = null;
        if (ValidCoord(destLat, destLng)) { dLat = destLat; dLng = destLng; }
        else if (!string.IsNullOrWhiteSpace(user.Destination) && ValidCoord(user.DestLat, user.DestLng)) { dLat = user.DestLat; dLng = user.DestLng; }
        var hasDestination = dLat.HasValue && dLng.HasValue;

        var radius = radiusKm.HasValue && radiusKm.Value >= 0.5
            ? Math.Clamp(radiusKm.Value, 0.5, 25.0)
            : (user.SearchRadiusKm >= 0.5 ? Math.Clamp(user.SearchRadiusKm, 0.5, 25.0) : InstantDefaultRadiusKm);

        var now = DateTime.UtcNow;
        var open = await _db.RideSessions
            .Include(r => r.HostUser)
            .Include(r => r.Participants)
            .Where(r => r.Status == "Open" && r.HostUserId != user.Id && r.DepartureTime >= now.AddMinutes(-5))
            .ToListAsync();

        var candidates = new List<(RideSession Ride, double Score, double PickupKm, double? DropKm, double MinsToDeparture, int SeatsLeft, bool SameDirection)>();
        foreach (var r in open)
        {
            // 1. Seats + preference flags
            var taken = 1 + r.Participants.Count(p => p.Status != "Rejected");
            var seatsLeft = r.SeaterTier - taken;
            if (seatsLeft <= 0) continue;
            if (!CheckCompatibility(user, r).Compatible) continue;                        // GenderFilter
            if (r.VerifiedOnly && !string.Equals(user.VerificationStatus, "Verified", StringComparison.OrdinalIgnoreCase)) continue;
            if (r.StudentsOnly && !string.Equals(user.CommuterType, "Student", StringComparison.OrdinalIgnoreCase)) continue;

            // 3. Pickup hub within the search radius
            var pickupKm = FareCalculator.CalculateHaversineKm(uLat, uLng, r.PickupLatitude, r.PickupLongitude);
            if (pickupKm > radius) continue;

            // 2. Urgency: Instant parties and departures inside 30 minutes come first
            var mins = (r.DepartureTime - now).TotalMinutes;
            if (mins > 120) continue; // "right now" matching, not next-day planning

            double score = 100;
            score -= pickupKm / radius * 30.0;
            if (string.Equals(r.BookingUrgency, "Instant", StringComparison.OrdinalIgnoreCase)) score += 25;
            if (mins <= 30) score += 20; else if (mins <= 60) score += 8;
            if (seatsLeft == 1) score += 3; // helps fill a nearly full car

            // 4. Destination proximity boost
            double? dropKm = null;
            var sameDirection = true;
            if (hasDestination)
            {
                dropKm = FareCalculator.CalculateHaversineKm(dLat!.Value, dLng!.Value, r.DropoffLatitude, r.DropoffLongitude);
                sameDirection = dropKm <= InstantDestinationMatchKm;
                if (sameDirection) score += 30 - (dropKm.Value / InstantDestinationMatchKm) * 10.0;
                else score -= 25;
            }

            candidates.Add((r, score, pickupKm, dropKm, mins, seatsLeft, sameDirection));
        }

        // "Heading the same way": when we know where the rider is going, only same-direction rides count.
        var ranked = candidates
            .Where(c => !hasDestination || c.SameDirection)
            .OrderByDescending(c => Math.Round(c.Score, 2))
            .ThenBy(c => c.PickupKm)
            .ThenBy(c => c.Ride.Id)
            .Take(3)
            .ToList();

        var matches = ranked.Select(c =>
        {
            var r = c.Ride;
            var meters = (int)Math.Round(c.PickupKm * 1000.0);
            var hostName = r.HostUser?.FullName ?? "Wayfriend";
            return new
            {
                partyId = r.Id,
                hostName,
                hostInitials = GetInitials(hostName),
                hostAvatarUrl = AvatarHelper.CleanUrl(r.HostUser?.AvatarUrl),
                origin = r.OriginHub,
                destination = r.DestinationHub,
                distanceMeters = meters,
                distanceLabel = meters < 1000 ? $"{meters} m away" : $"{c.PickupKm:0.0} km away",
                minutesToDeparture = (int)Math.Max(0, Math.Round(c.MinsToDeparture)),
                departureUtc = RideProximity.ToUtcIso(r.DepartureTime),
                splitFare = Math.Ceiling(r.EstimatedTotalFare / Math.Max(1, r.SeaterTier)),
                seatsLeft = c.SeatsLeft,
                seaterTier = r.SeaterTier,
                isInstant = string.Equals(r.BookingUrgency, "Instant", StringComparison.OrdinalIgnoreCase),
                sameDirection = c.SameDirection,
                dropoffKm = c.DropKm.HasValue ? Math.Round(c.DropKm.Value, 1) : (double?)null,
                score = Math.Round(c.Score, 1)
            };
        }).ToList();

        return Json(new
        {
            status = matches.Count > 0 ? "matched" : "no_match",
            matches,
            hasDestination,
            usedFallbackPosition,
            lat = uLat,
            lng = uLng,
            destLat = dLat,
            destLng = dLng,
            destinationLabel = hasDestination ? user.Destination : null,
            radiusKm = radius,
            serverNowUtc = now.ToString("O")
        });
    }

    /// <summary>
    /// "Start an Instant Party Here": creates an open Instant ride at the rider's position departing in 10 minutes.
    /// POST /Rides/StartInstantParty (form-encoded: lat, lng, originLabel?, destLat?, destLng?, destLabel?)
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> StartInstantParty(double? lat, double? lng, string? originLabel = null,
        double? destLat = null, double? destLng = null, string? destLabel = null)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Unauthorized();

        var active = await FindActivePartyAsync(user.Id);
        if (active != null)
        {
            return Json(new
            {
                status = "already_in_party",
                partyId = active.Id,
                url = Url.Action(nameof(MyParty), "Rides", new { id = active.Id }),
                message = "You're already in an active party."
            });
        }

        var oLat = ValidCoord(lat, lng) ? lat!.Value : (ValidCoord(user.PickupLat, user.PickupLng) ? user.PickupLat : DefaultPickupLat);
        var oLng = ValidCoord(lat, lng) ? lng!.Value : (ValidCoord(user.PickupLat, user.PickupLng) ? user.PickupLng : DefaultPickupLng);

        double dLat, dLng;
        string dLabel;
        if (ValidCoord(destLat, destLng))
        {
            dLat = destLat!.Value; dLng = destLng!.Value;
            dLabel = !string.IsNullOrWhiteSpace(destLabel) ? destLabel.Trim() : user.Destination;
        }
        else if (!string.IsNullOrWhiteSpace(user.Destination) && ValidCoord(user.DestLat, user.DestLng))
        {
            dLat = user.DestLat; dLng = user.DestLng; dLabel = user.Destination;
        }
        else
        {
            // No destination anywhere: open party that others can still join; the host can edit it in My Party.
            dLat = oLat; dLng = oLng; dLabel = "Destination to be set";
        }

        var oLabel = !string.IsNullOrWhiteSpace(originLabel)
            ? originLabel.Trim()
            : (FareCalculator.CalculateHaversineKm(oLat, oLng, user.PickupLat, user.PickupLng) < 0.3 && !string.IsNullOrWhiteSpace(user.Location)
                ? user.Location
                : $"Pinned location ({oLat:F4}, {oLng:F4})");

        const int tier = 4;
        var straightKm = FareCalculator.CalculateHaversineKm(oLat, oLng, dLat, dLng);
        var roadKm = FareCalculator.EstimateRoadDistanceKm(straightKm);
        var fare = FareCalculator.CalculateGrabFare(roadKm, null, tier);

        user.PickupLat = oLat;
        user.PickupLng = oLng;
        user.Location = DbStringHelper.Truncate(oLabel, 160);
        await _userManager.UpdateAsync(user);

        var session = new RideSession
        {
            HostUserId = user.Id,
            OriginHub = DbStringHelper.Truncate(oLabel, 150),
            DestinationHub = DbStringHelper.Truncate(dLabel, 150),
            PickupLatitude = oLat,
            PickupLongitude = oLng,
            DropoffLatitude = dLat,
            DropoffLongitude = dLng,
            DepartureTime = DateTime.UtcNow.AddMinutes(10),
            BookingUrgency = "Instant",
            RequiresHostApproval = false,
            MaxSeats = tier,
            SeaterTier = tier,
            EstimatedTotalFare = fare.EstimatedTotal,
            RideProvider = "GrabCar",
            Status = "Open",
            PartyCode = DbStringHelper.Truncate($"WF{Random.Shared.Next(100000, 999999)}", 12),
            BoardingPin = Random.Shared.Next(1000, 9999).ToString(),
            GenderFilter = DbStringHelper.Truncate(string.IsNullOrWhiteSpace(user.GenderPreference) ? "Anyone" : user.GenderPreference, 30),
            HostSeat = "L2",
            LuggageCount = 0,
            Notes = "Instant party. Meet at the pinned spot."
        };
        _db.RideSessions.Add(session);
        await _db.SaveChangesAsync();

        _db.ChatMessages.Add(new ChatMessage
        {
            RideSessionId = session.Id,
            SenderUserId = user.Id,
            IsSystem = true,
            Content = $"{user.FullName} started an Instant party (leaving in 10 minutes)."
        });
        await _db.SaveChangesAsync();

        await _hub.Clients.Group("discover-lobby").SendAsync("PartyListUpdated");

        TempData["ToastMessage"] = "Instant party is live! Leaving in 10 minutes.";
        return Json(new
        {
            status = "created",
            partyId = session.Id,
            url = Url.Action(nameof(MyParty), "Rides", new { id = session.Id })
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> HandleRequest(int requestId, string decision)
    {
        var participant = await _db.MatchParticipants
            .Include(p => p.PassengerUser)
            .Include(p => p.RideSession).ThenInclude(r => r!.HostUser)
            .Include(p => p.RideSession).ThenInclude(r => r!.Participants).ThenInclude(mp => mp.PassengerUser)
            .FirstOrDefaultAsync(p => p.Id == requestId);

        if (participant != null)
        {
            participant.Status = decision == "Accept" ? "Accepted" : "Rejected";
            await _db.SaveChangesAsync();

            var session = participant.RideSession;
            if (session != null && participant.Status == "Accepted")
            {
                var totalAccepted = 1 + session.Participants.Count(p => p.Status == "Accepted");
                if (totalAccepted >= session.SeaterTier && session.Status == "Open")
                {
                    await CompleteMatchAndGenerateChatAsync(session);
                    TempData["MatchJustCompleted"] = "true";
                }
            }

            await _hub.Clients.Group("discover-lobby").SendAsync("PartyListUpdated");
            TempData["ToastMessage"] = $"{participant.PassengerUser?.FullName ?? "Wayfriend"} {participant.Status.ToLowerInvariant()}";
            return RedirectToAction(nameof(MyParty), new { id = participant.RideSessionId });
        }
        return RedirectToAction(nameof(MyParty));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdatePartySettings(int id, string preference, int maxPassengers, string notes, bool requiresHostApproval = false)
    {
        var user = await _userManager.GetUserAsync(User);
        var session = await _db.RideSessions.FirstOrDefaultAsync(r => r.Id == id && user != null && r.HostUserId == user.Id);
        if (session != null)
        {
            session.GenderFilter = string.IsNullOrWhiteSpace(preference) ? "Anyone" : preference.Trim();
            session.SeaterTier = maxPassengers == 6 ? 6 : 4;
            session.MaxSeats = session.SeaterTier;
            session.Notes = notes?.Trim() ?? "";
            session.RequiresHostApproval = requiresHostApproval;
            await _db.SaveChangesAsync();
            await _hub.Clients.Group("discover-lobby").SendAsync("PartyListUpdated");
            await _hub.Clients.Group($"ride-{id}").SendAsync("PartyListUpdated");
        }
        TempData["ToastMessage"] = "Party settings updated";
        return RedirectToAction(nameof(MyParty), new { id });
    }

    public async Task<IActionResult> Activity()
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return RedirectToAction("Login", "Account");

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
            var split = myPart?.SplitAmount ?? Math.Ceiling(s.EstimatedTotalFare / Math.Max(1, s.SeaterTier));
            return new RideActivityItem
            {
                Id = s.Id,
                Origin = s.OriginHub,
                Destination = s.DestinationHub,
                Title = $"{s.OriginHub} → {s.DestinationHub}",
                VehicleLabel = isHost
                    ? $"{s.SeaterTier}-Seater GrabCar • Hosting (Seat {s.HostSeat})"
                    : $"{s.SeaterTier}-Seater GrabCar • Joined {s.HostUser?.FullName} (Seat {myPart?.ChosenSeat ?? "R2"})",
                DateLabel = s.CreatedAt.ToLocalTime().ToString("MMM dd • h:mm tt"),
                Status = s.Status == "Open" ? (isHost ? "Hosting" : (myPart?.Status ?? "Joined")) : s.Status,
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
        var dbRides = await _db.RideSessions
            .Include(r => r.HostUser)
            .Include(r => r.Participants).ThenInclude(p => p.PassengerUser)
            .Where(r => r.Status == "Open")
            .OrderByDescending(r => r.CreatedAt)
            .ToListAsync();

        var list = dbRides.Select(r =>
        {
            var distKm = FareCalculator.CalculateHaversineKm(user.PickupLat, user.PickupLng, r.PickupLatitude, r.PickupLongitude);
            var meters = (int)Math.Round(distKm * 1000.0);
            var taken = new List<string> { r.HostSeat };
            taken.AddRange(r.Participants.Where(p => p.Status != "Rejected").Select(p => p.ChosenSeat));

            var seatsLeft = Math.Max(0, r.SeaterTier - taken.Count);
            if (seatsLeft <= 0)
                return (RidePartyItem?)null;

            var hostName = r.HostUser?.FullName ?? "Wayfriend";
            var initials = GetInitials(hostName);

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
                    AvatarBg = memberColors[idx++ % memberColors.Length]
                });
            }
            var splitFare = Math.Ceiling(r.EstimatedTotalFare / Math.Max(1, r.SeaterTier));
            var peakHigh = Math.Round(r.EstimatedTotalFare * 1.28m, 0);
            var splitFareHigh = Math.Ceiling(peakHigh / Math.Max(1, r.SeaterTier));
            var currentOccupied = Math.Max(1, taken.Count);
            var currentSplitFare = Math.Ceiling(r.EstimatedTotalFare / currentOccupied);
            var isHost = r.HostUserId == user.Id;
            var isJoined = isHost || r.Participants.Any(p => p.PassengerUserId == user.Id && p.Status != "Rejected");
            var minsToDep = (int)Math.Max(1, Math.Round((r.DepartureTime - DateTime.UtcNow).TotalMinutes));
            var isUpcoming = string.Equals(r.BookingUrgency, "Upcoming", StringComparison.OrdinalIgnoreCase);
            var isInstant = string.Equals(r.BookingUrgency, "Instant", StringComparison.OrdinalIgnoreCase);
            var inRadius = distKm <= radiusKm || isHost;
            var (isCompatible, incompatReason) = isHost ? (true, null) : CheckCompatibility(user, r);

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
                SeaterTier = r.SeaterTier,
                OccupiedSeats = taken.Count,
                DistanceLabel = isHost
                    ? "YOUR HOSTED PARTY"
                    : (meters < 1000 ? $"{meters}M AWAY FROM YOU!" : $"{distKm:0.0}KM AWAY FROM YOU!"),
                DistanceMeters = meters,
                MatchScore = matchScore,
                BadgeText = isHost ? "HOSTING" : (isUpcoming ? "UPCOMING" : (isInstant ? "INSTANT" : "URGENT")),
                IsUrgent = !isUpcoming || isHost,
                SeatsAvailable = seatsLeft,
                EstimatedFare = r.EstimatedTotalFare,
                PeakHighFare = peakHigh,
                SplitFare = splitFare,
                SplitFareHigh = splitFareHigh,
                CurrentSplitFare = currentSplitFare,
                DepartureLabel = isUpcoming
                    ? r.DepartureTime.ToLocalTime().ToString("MMM d • h:mm tt")
                    : (minsToDep <= 2 ? "Leaving now" : $"In {minsToDep} mins"),
                DepartureUtc = RideProximity.ToUtcIso(r.DepartureTime),
                BookingUrgency = isUpcoming ? "Upcoming" : (isInstant ? "Instant" : "Urgent"),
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
                p.Origin.Contains(term, StringComparison.OrdinalIgnoreCase));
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
        var summary = $"Wayfriends completed! ({count}/{session.SeaterTier}) — {string.Join(", ", memberNames.Distinct())} are now in this group chat.";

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
        <= 22 => (1, "18-22"),
        <= 27 => (2, "23-27"),
        <= 35 => (3, "28-35"),
        <= 45 => (4, "36-45"),
        _ => (5, "46+")
    };

    private static (bool Compatible, string? Reason) CheckCompatibility(ApplicationUser user, RideSession session)
    {
        var pref = (session.GenderFilter ?? "Anyone").Trim();
        if (string.Equals(pref, "Same sex as you", StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrWhiteSpace(session.HostUser?.Gender) &&
            !string.Equals(user.Gender, session.HostUser.Gender, StringComparison.OrdinalIgnoreCase))
        {
            return (false, "Same-sex preference");
        }
        if (string.Equals(pref, "Same age as you", StringComparison.OrdinalIgnoreCase) &&
            session.HostUser?.Age > 0 && user.Age > 0)
        {
            var userBracket = GetAgeBracket(user.Age.Value);
            var hostBracket = GetAgeBracket(session.HostUser.Age.Value);
            if (Math.Abs(userBracket.Index - hostBracket.Index) > 1)
            {
                return (false, $"Age bracket ({hostBracket.Label})");
            }
        }
        return (true, null);
    }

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
                time = p.JoinedAt.ToLocalTime().ToString("h:mm tt")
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
            var msg = j.RideSession.Status == "Cancelled"
                ? "The host has cancelled the party."
                : (j.RideSession.Status == "Matched"
                    ? "Wayfriends completed! Group chat is ready."
                    : (j.Status == "Accepted" ? "Host approved your join request!" : "Waiting for host approval..."));
            items.Add(new
            {
                type = j.RideSession.Status == "Cancelled" ? "cancelled" : "status",
                title = $"{j.RideSession.HostUser?.FullName ?? "Party"} • {j.RideSession.DestinationHub}",
                subtitle = msg,
                url = j.RideSession.Status == "Matched" ? $"/Messages/Chat?id=ride-{j.RideSessionId}" : $"/Rides/MyParty?id={j.RideSessionId}",
                time = j.JoinedAt.ToLocalTime().ToString("h:mm tt")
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
