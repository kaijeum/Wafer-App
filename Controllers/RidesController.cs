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
        ViewBag.Pickup = user.Location;
        ViewBag.PickupLat = user.PickupLat;
        ViewBag.PickupLng = user.PickupLng;
        ViewBag.Destination = user.Destination;
        ViewBag.DestLat = user.DestLat;
        ViewBag.DestLng = user.DestLng;
        ViewBag.RadiusKm = activeRadius;
        ViewBag.DefaultRadiusKm = defaultRadius;
        ViewBag.TripDistanceKm = roadKm;
        ViewBag.Fare4 = fare4;
        ViewBag.Fare6 = fare6;
        ViewBag.WalletBalance = user.WalletBalance;
        ViewBag.SelectedParty = enriched.FirstOrDefault(p => p.Id == selectedId) ?? enriched.FirstOrDefault();

        return View(enriched);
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
                hostMbti = p.HostMbti,
                origin = p.Origin,
                originLat = p.OriginLat,
                originLng = p.OriginLng,
                destination = p.Destination,
                destLat = p.DestLat,
                destLng = p.DestLng,
                vehicleLabel = p.VehicleLabel,
                seaterTier = p.SeaterTier,
                distanceLabel = p.DistanceLabel,
                distanceMeters = p.DistanceMeters,
                matchScore = p.MatchScore,
                inRadius = p.DistanceMeters <= activeRadius * 1000.0,
                badgeText = p.BadgeText,
                isUrgent = p.IsUrgent,
                seatsAvailable = p.SeatsAvailable,
                takenSeats = p.TakenSeats,
                estimatedFare = p.EstimatedFare,
                splitFare = p.SplitFare,
                currentSplitFare = p.CurrentSplitFare,
                departureLabel = p.DepartureLabel,
                partyCode = p.PartyCode,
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
    public async Task<IActionResult> JoinParty(int id, string? seat = null, string? paymentMethod = "Wallet")
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return RedirectToAction("Login", "Account");

        var session = await _db.RideSessions
            .Include(r => r.HostUser)
            .Include(r => r.Participants)
            .FirstOrDefaultAsync(r => r.Id == id);

        if (session == null || session.Status == "Cancelled" || session.Status == "Completed")
        {
            TempData["ToastMessage"] = "This ride party is no longer open.";
            return RedirectToAction(nameof(Discover));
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
            TempData["ToastMessage"] = "This party is already full.";
            return RedirectToAction(nameof(Discover), new { selectedId = id });
        }

        var splitFare = Math.Ceiling(session.EstimatedTotalFare / Math.Max(1, session.SeaterTier));
        var payMethod = string.Equals(paymentMethod, "Cash", StringComparison.OrdinalIgnoreCase) ? "Cash" : "Wallet";

        if (payMethod == "Wallet")
        {
            if (user.WalletBalance < splitFare)
            {
                TempData["ToastMessage"] = $"Insufficient Wallet balance (need ₱{splitFare:0}). Top up in Wallet or pay Cash.";
                return RedirectToAction(nameof(Discover), new { selectedId = id });
            }

            user.WalletBalance -= splitFare;
            await _userManager.UpdateAsync(user);

            _db.WalletTransactions.Add(new WalletTransaction
            {
                UserId = user.Id,
                Type = "RideSplit",
                Title = $"Ride Split • {session.OriginHub} → {session.DestinationHub}",
                ChannelOrNote = $"{session.SeaterTier}-Seater GrabCar • Code {session.PartyCode}",
                ReferenceCode = $"WF-RID-{Random.Shared.Next(1000, 9999)}",
                Amount = -splitFare,
                BalanceAfter = user.WalletBalance
            });
        }

        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { session.HostSeat };
        foreach (var p in session.Participants.Where(p => p.Status != "Rejected"))
            taken.Add(p.ChosenSeat);

        var allSeats = session.SeaterTier == 6
            ? new[] { "L1", "L2", "M1", "R1", "L3", "R2" }
            : new[] { "L1", "L2", "M1", "R2" };
        var chosenSeat = !string.IsNullOrWhiteSpace(seat) && !taken.Contains(seat)
            ? seat.Trim()
            : allSeats.FirstOrDefault(s => !taken.Contains(s)) ?? "R2";

        _db.MatchParticipants.Add(new MatchParticipant
        {
            RideSessionId = session.Id,
            PassengerUserId = user.Id,
            SplitAmount = splitFare,
            Status = "Accepted",
            ChosenSeat = chosenSeat,
            PaymentMethod = payMethod
        });

        _db.ChatMessages.Add(new ChatMessage
        {
            RideSessionId = session.Id,
            SenderUserId = user.Id,
            Content = $"{user.FullName} joined the ride (Seat {chosenSeat}, {payMethod})."
        });

        await _db.SaveChangesAsync();
        await _hub.Clients.Group("discover-lobby").SendAsync("PartyListUpdated");
        await _hub.Clients.Group($"ride-{session.Id}").SendAsync("ReceiveMessage", new
        {
            senderUserId = user.Id,
            senderName = user.FullName,
            initials = string.Join("", user.FullName.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(w => w[0])).ToUpperInvariant(),
            content = $"{user.FullName} joined the ride (Seat {chosenSeat}, {payMethod}).",
            sentAt = DateTime.UtcNow,
            timeLabel = DateTime.Now.ToString("h:mm tt")
        });

        TempData["ToastMessage"] = payMethod == "Wallet"
            ? $"Joined {session.HostUser?.FullName}'s party (Seat {chosenSeat}) • Paid ₱{splitFare:0} via Wallet!"
            : $"Joined {session.HostUser?.FullName}'s party (Seat {chosenSeat}) • Pay ₱{splitFare:0} cash on ride.";

        return RedirectToAction(nameof(MyParty), new { id = session.Id });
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
            if (string.Equals(part.PaymentMethod, "Wallet", StringComparison.OrdinalIgnoreCase) && part.SplitAmount > 0)
            {
                user.WalletBalance += part.SplitAmount;
                await _userManager.UpdateAsync(user);
                _db.WalletTransactions.Add(new WalletTransaction
                {
                    UserId = user.Id,
                    Type = "TopUp",
                    Title = "Ride Split Refund",
                    ChannelOrNote = $"Left Party #{id}",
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

        var session = await _db.RideSessions.FirstOrDefaultAsync(r => r.Id == id && r.HostUserId == user.Id);
        if (session != null)
        {
            session.Status = status == "Cancelled" ? "Cancelled" : "Completed";
            await _db.SaveChangesAsync();
            await _hub.Clients.Group("discover-lobby").SendAsync("PartyListUpdated");
            TempData["ToastMessage"] = $"Ride party marked as {session.Status}.";
        }

        return RedirectToAction(nameof(Activity));
    }

    [HttpGet]
    public async Task<IActionResult> Create()
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return RedirectToAction("Login", "Account");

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
            Origin = user.Location,
            OriginLat = user.PickupLat,
            OriginLng = user.PickupLng,
            Destination = user.Destination,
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
        double? originLat = null,
        double? originLng = null,
        double? destLat = null,
        double? destLng = null,
        double? distanceKm = null,
        double? durationMins = null)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return RedirectToAction("Login", "Account");

        var tier = seaterTier == 6 ? 6 : 4;
        var cleanOrigin = string.IsNullOrWhiteSpace(origin) ? user.Location : origin.Trim();
        var cleanDest = string.IsNullOrWhiteSpace(destination) ? user.Destination : destination.Trim();
        var cleanSeat = string.IsNullOrWhiteSpace(chosenSeat) ? "L2" : chosenSeat.Trim();
        var cleanCode = string.IsNullOrWhiteSpace(passcode) ? $"WF{Random.Shared.Next(100000, 999999)}" : passcode.Trim().ToUpperInvariant();
        if (cleanCode.Length > 12) cleanCode = cleanCode[..12];

        var oLat = originLat ?? user.PickupLat;
        var oLng = originLng ?? user.PickupLng;
        var dLat = destLat ?? user.DestLat;
        var dLng = destLng ?? user.DestLng;

        var straightKm = FareCalculator.CalculateHaversineKm(oLat, oLng, dLat, dLng);
        var roadKm = distanceKm.HasValue && distanceKm.Value > 0
            ? Math.Round(distanceKm.Value, 2)
            : FareCalculator.EstimateRoadDistanceKm(straightKm);

        var fare = FareCalculator.CalculateGrabFare(roadKm, durationMins, tier);

        user.Location = cleanOrigin;
        user.PickupLat = oLat;
        user.PickupLng = oLng;
        user.Destination = cleanDest;
        user.DestLat = dLat;
        user.DestLng = dLng;
        user.SearchRadiusKm = fare.RecommendedRadiusKm;
        await _userManager.UpdateAsync(user);

        var session = new RideSession
        {
            HostUserId = user.Id,
            OriginHub = cleanOrigin.Length > 150 ? cleanOrigin[..150] : cleanOrigin,
            DestinationHub = cleanDest.Length > 150 ? cleanDest[..150] : cleanDest,
            PickupLatitude = oLat,
            PickupLongitude = oLng,
            DropoffLatitude = dLat,
            DropoffLongitude = dLng,
            DepartureTime = DateTime.UtcNow.AddMinutes(10),
            MaxSeats = tier,
            SeaterTier = tier,
            EstimatedTotalFare = fare.EstimatedTotal,
            RideProvider = "GrabCar",
            Status = "Open",
            PartyCode = cleanCode,
            BoardingPin = Random.Shared.Next(1000, 9999).ToString(),
            GenderFilter = string.IsNullOrWhiteSpace(preference) ? "Anyone" : preference.Trim(),
            HostSeat = cleanSeat,
            LuggageCount = Math.Clamp(luggageCount, 0, 6),
            Notes = notes?.Trim()
        };

        _db.RideSessions.Add(session);
        await _db.SaveChangesAsync();

        _db.ChatMessages.Add(new ChatMessage
        {
            RideSessionId = session.Id,
            SenderUserId = user.Id,
            Content = $"{user.FullName} created this {tier}-seater GrabCar party ({cleanOrigin} → {cleanDest})."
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
                .Where(r => r.Status == "Open" &&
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
            ChosenSeat = session.HostUserId == user.Id
                ? session.HostSeat
                : (session.Participants.FirstOrDefault(p => p.PassengerUserId == user.Id)?.ChosenSeat ?? "R2"),
            Passcode = session.PartyCode,
            Status = session.Status,
            LuggageCount = session.LuggageCount,
            Preference = session.GenderFilter ?? "Anyone",
            Notes = session.Notes ?? "",
            Requests = session.Participants.Select(p => new JoinRequestItem
            {
                Id = p.Id,
                UserId = p.PassengerUserId,
                Name = p.PassengerUser?.FullName ?? "Wayfriend",
                Initials = string.Join("", (p.PassengerUser?.FullName ?? "WF").Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(w => w[0])).ToUpperInvariant(),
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
        room.SplitFare = Math.Ceiling(room.EstimatedFare / Math.Max(1, room.SeaterTier));

        var nearby = await BuildLivePartiesAsync(user, user.SearchRadiusKm, null);

        ViewBag.NearbyPins = nearby.Take(8).ToList();
        ViewBag.RadiusKm = user.SearchRadiusKm;
        ViewBag.FareEstimate = fare;
        ViewBag.IsHost = room.IsHost;
        return View(room);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> HandleRequest(int requestId, string decision)
    {
        var participant = await _db.MatchParticipants
            .Include(p => p.PassengerUser)
            .FirstOrDefaultAsync(p => p.Id == requestId);

        if (participant != null)
        {
            participant.Status = decision == "Accept" ? "Accepted" : "Rejected";
            await _db.SaveChangesAsync();
            await _hub.Clients.Group("discover-lobby").SendAsync("PartyListUpdated");
            TempData["ToastMessage"] = $"{participant.PassengerUser?.FullName ?? "Wayfriend"} {participant.Status.ToLowerInvariant()}";
        }
        return RedirectToAction(nameof(MyParty));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdatePartySettings(int id, string preference, int maxPassengers, string notes)
    {
        var user = await _userManager.GetUserAsync(User);
        var session = await _db.RideSessions.FirstOrDefaultAsync(r => r.Id == id && user != null && r.HostUserId == user.Id);
        if (session != null)
        {
            session.GenderFilter = string.IsNullOrWhiteSpace(preference) ? "Anyone" : preference.Trim();
            session.SeaterTier = maxPassengers == 6 ? 6 : 4;
            session.MaxSeats = session.SeaterTier;
            session.Notes = notes?.Trim() ?? "";
            await _db.SaveChangesAsync();
            await _hub.Clients.Group("discover-lobby").SendAsync("PartyListUpdated");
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
            user.Location = pickup.Trim();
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
            user.Destination = destination.Trim();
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
            .Include(r => r.Participants)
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
            var hostName = r.HostUser?.FullName ?? "Wayfriend";
            var initials = string.Join("", hostName.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(w => w[0])).ToUpperInvariant();
            var splitFare = Math.Ceiling(r.EstimatedTotalFare / Math.Max(1, r.SeaterTier));
            var currentOccupied = Math.Max(1, taken.Count);
            var currentSplitFare = Math.Ceiling(r.EstimatedTotalFare / currentOccupied);
            var isHost = r.HostUserId == user.Id;
            var isJoined = isHost || r.Participants.Any(p => p.PassengerUserId == user.Id && p.Status != "Rejected");
            var minsToDep = (int)Math.Max(1, Math.Round((r.DepartureTime - DateTime.UtcNow).TotalMinutes));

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
                HostMbti = r.HostUser?.Mbti ?? "ENFP",
                Origin = r.OriginHub,
                OriginLat = r.PickupLatitude,
                OriginLng = r.PickupLongitude,
                Destination = r.DestinationHub,
                DestLat = r.DropoffLatitude,
                DestLng = r.DropoffLongitude,
                VehicleLabel = $"{r.SeaterTier}-Seater GrabCar",
                SeaterTier = r.SeaterTier,
                DistanceLabel = isHost
                    ? "YOUR HOSTED PARTY"
                    : (meters < 1000 ? $"{meters}M AWAY FROM YOU!" : $"{distKm:0.0}KM AWAY FROM YOU!"),
                DistanceMeters = meters,
                MatchScore = matchScore,
                BadgeText = isHost ? "HOSTING" : (minsToDep <= 8 ? "URGENT" : "OPEN"),
                IsUrgent = minsToDep <= 8 || isHost,
                SeatsAvailable = seatsLeft,
                EstimatedFare = r.EstimatedTotalFare,
                SplitFare = splitFare,
                CurrentSplitFare = currentSplitFare,
                DepartureLabel = minsToDep <= 2 ? "Leaving now" : $"In {minsToDep} mins",
                PartyCode = r.PartyCode,
                TakenSeats = taken,
                Preference = r.GenderFilter ?? (r.StudentsOnly ? "Students only" : "Anyone"),
                Notes = string.IsNullOrWhiteSpace(r.Notes) ? "Meet at pinned pickup spot." : r.Notes,
                Joined = isJoined,
                IsHost = isHost
            };
        }).AsEnumerable();

        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            list = list.Where(p =>
                p.HostName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                p.Destination.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                p.Origin.Contains(term, StringComparison.OrdinalIgnoreCase));
        }

        return list
            .OrderBy(p => p.DistanceMeters <= radiusKm * 1000.0 ? 0 : 1)
            .ThenByDescending(p => p.MatchScore)
            .ThenBy(p => p.DistanceMeters)
            .ToList();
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
