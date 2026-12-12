using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Wafer.Services;

namespace Wafer.Controllers;

[Authorize]
public class RidesController : Controller
{
    private readonly WaferAppState _state;

    public RidesController(WaferAppState state)
    {
        _state = state;
    }

    public IActionResult Discover(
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
        ApplyRouteIfProvided(pickup, pickupLat, pickupLng, destination, destLat, destLng, radiusKm);

        var pLat = _state.CurrentUser.PickupLat;
        var pLng = _state.CurrentUser.PickupLng;
        var dLat = _state.CurrentUser.DestLat;
        var dLng = _state.CurrentUser.DestLng;

        var straightKm = FareCalculator.CalculateHaversineKm(pLat, pLng, dLat, dLng);
        var roadKm = FareCalculator.EstimateRoadDistanceKm(straightKm);
        var defaultRadius = FareCalculator.CalculateDefaultRadiusKm(roadKm);
        var activeRadius = radiusKm.HasValue && radiusKm.Value >= 0.5
            ? Math.Clamp(Math.Round(radiusKm.Value, 1), 0.5, 25.0)
            : (_state.CurrentUser.SearchRadiusKm >= 0.5 ? _state.CurrentUser.SearchRadiusKm : defaultRadius);

        _state.CurrentUser.SearchRadiusKm = activeRadius;

        var enriched = BuildEnrichedParties(pLat, pLng, activeRadius, q);

        var fare4 = FareCalculator.CalculateGrabFare(roadKm, null, 4);
        var fare6 = FareCalculator.CalculateGrabFare(roadKm, null, 6);

        ViewBag.SearchQuery = q ?? "";
        ViewBag.Pickup = _state.CurrentUser.Location;
        ViewBag.PickupLat = pLat;
        ViewBag.PickupLng = pLng;
        ViewBag.Destination = _state.CurrentUser.Destination;
        ViewBag.DestLat = dLat;
        ViewBag.DestLng = dLng;
        ViewBag.RadiusKm = activeRadius;
        ViewBag.DefaultRadiusKm = defaultRadius;
        ViewBag.TripDistanceKm = roadKm;
        ViewBag.Fare4 = fare4;
        ViewBag.Fare6 = fare6;
        ViewBag.SelectedParty = enriched.FirstOrDefault(p => p.Id == selectedId) ?? enriched.FirstOrDefault();

        return View(enriched);
    }

    [HttpGet]
    public IActionResult NearbyParties(
        double lat,
        double lng,
        double? destLat = null,
        double? destLng = null,
        double? radiusKm = null,
        string? q = null)
    {
        var dLat = destLat ?? _state.CurrentUser.DestLat;
        var dLng = destLng ?? _state.CurrentUser.DestLng;
        var straightKm = FareCalculator.CalculateHaversineKm(lat, lng, dLat, dLng);
        var roadKm = FareCalculator.EstimateRoadDistanceKm(straightKm);
        var defaultRadius = FareCalculator.CalculateDefaultRadiusKm(roadKm);
        var activeRadius = radiusKm.HasValue && radiusKm.Value >= 0.5
            ? Math.Clamp(Math.Round(radiusKm.Value, 1), 0.5, 25.0)
            : defaultRadius;

        var parties = BuildEnrichedParties(lat, lng, activeRadius, q);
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
                inRadius = p.DistanceMeters <= activeRadius * 1000.0,
                badgeText = p.BadgeText,
                isUrgent = p.IsUrgent,
                seatsAvailable = p.SeatsAvailable,
                estimatedFare = p.EstimatedFare,
                splitFare = p.SplitFare,
                departureLabel = p.DepartureLabel,
                partyCode = p.PartyCode,
                preference = p.Preference,
                notes = p.Notes,
                joined = p.Joined
            })
        });
    }

    [HttpPost]
    public IActionResult UpdateRoute([FromBody] RouteUpdateRequest req)
    {
        if (req == null) return BadRequest();

        ApplyRouteIfProvided(
            req.Pickup,
            req.PickupLat,
            req.PickupLng,
            req.Destination,
            req.DestLat,
            req.DestLng,
            req.RadiusKm);

        var pLat = _state.CurrentUser.PickupLat;
        var pLng = _state.CurrentUser.PickupLng;
        var dLat = _state.CurrentUser.DestLat;
        var dLng = _state.CurrentUser.DestLng;

        var straightKm = FareCalculator.CalculateHaversineKm(pLat, pLng, dLat, dLng);
        var roadKm = req.DistanceKm.HasValue && req.DistanceKm.Value > 0
            ? Math.Round(req.DistanceKm.Value, 2)
            : FareCalculator.EstimateRoadDistanceKm(straightKm);
        var defaultRadius = FareCalculator.CalculateDefaultRadiusKm(roadKm);
        var activeRadius = req.RadiusKm.HasValue && req.RadiusKm.Value >= 0.5
            ? Math.Clamp(Math.Round(req.RadiusKm.Value, 1), 0.5, 25.0)
            : defaultRadius;

        _state.CurrentUser.SearchRadiusKm = activeRadius;
        _state.HostedParty.Origin = _state.CurrentUser.Location;
        _state.HostedParty.OriginLat = pLat;
        _state.HostedParty.OriginLng = pLng;
        _state.HostedParty.Destination = _state.CurrentUser.Destination;
        _state.HostedParty.DestLat = dLat;
        _state.HostedParty.DestLng = dLng;
        _state.HostedParty.DistanceKm = roadKm;

        var fare = FareCalculator.CalculateGrabFare(roadKm, req.DurationMinutes, _state.HostedParty.SeaterTier);
        _state.HostedParty.EstimatedDurationMins = fare.DurationMinutes;
        _state.HostedParty.EstimatedFare = fare.EstimatedTotal;
        _state.HostedParty.SplitFare = fare.SplitFare;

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
    public IActionResult JoinParty(int id)
    {
        var party = _state.Parties.FirstOrDefault(p => p.Id == id);
        if (party != null)
        {
            if (!party.Joined && party.SeatsAvailable > 0)
            {
                party.Joined = true;
                party.SeatsAvailable = Math.Max(0, party.SeatsAvailable - 1);

                _state.Activities.Insert(0, new RideActivityItem
                {
                    Id = (_state.Activities.Max(a => (int?)a.Id) ?? 500) + 1,
                    Title = $"{party.Origin} → {party.Destination}",
                    VehicleLabel = $"{party.VehicleLabel} • Joined {party.HostName}",
                    DateLabel = "Today • " + party.DepartureLabel,
                    Status = "Joined Party",
                    SplitAmount = party.SplitFare,
                    PartyCode = party.PartyCode,
                    BoardingPin = Random.Shared.Next(1000, 9999).ToString(),
                    ThreadId = "jaxsjn12"
                });

                TempData["ToastMessage"] = $"Joined {party.HostName}'s party!";
            }
            else if (party.Joined)
            {
                TempData["ToastMessage"] = $"You are already in {party.HostName}'s party";
            }
        }
        return RedirectToAction(nameof(Discover), new { selectedId = id });
    }

    [HttpGet]
    public IActionResult Create()
    {
        ViewBag.CurrentLocation = _state.CurrentUser.Location;
        ViewBag.PickupLat = _state.CurrentUser.PickupLat;
        ViewBag.PickupLng = _state.CurrentUser.PickupLng;
        ViewBag.DestLat = _state.CurrentUser.DestLat;
        ViewBag.DestLng = _state.CurrentUser.DestLng;

        var straightKm = FareCalculator.CalculateHaversineKm(
            _state.CurrentUser.PickupLat, _state.CurrentUser.PickupLng,
            _state.CurrentUser.DestLat, _state.CurrentUser.DestLng);
        var roadKm = FareCalculator.EstimateRoadDistanceKm(straightKm);
        ViewBag.Fare4 = FareCalculator.CalculateGrabFare(roadKm, null, 4);
        ViewBag.Fare6 = FareCalculator.CalculateGrabFare(roadKm, null, 6);

        return View(_state.HostedParty);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult Create(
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
        var tier = seaterTier == 6 ? 6 : 4;
        var cleanOrigin = string.IsNullOrWhiteSpace(origin) ? _state.CurrentUser.Location : origin.Trim();
        var cleanDest = string.IsNullOrWhiteSpace(destination) ? "Sampaloc, Manila" : destination.Trim();
        var cleanSeat = string.IsNullOrWhiteSpace(chosenSeat) ? "L2" : chosenSeat.Trim();
        var cleanCode = string.IsNullOrWhiteSpace(passcode) ? "PXYNH2D12" : passcode.Trim().ToUpperInvariant();

        var oLat = originLat ?? _state.CurrentUser.PickupLat;
        var oLng = originLng ?? _state.CurrentUser.PickupLng;
        var dLat = destLat ?? _state.CurrentUser.DestLat;
        var dLng = destLng ?? _state.CurrentUser.DestLng;

        var straightKm = FareCalculator.CalculateHaversineKm(oLat, oLng, dLat, dLng);
        var roadKm = distanceKm.HasValue && distanceKm.Value > 0
            ? Math.Round(distanceKm.Value, 2)
            : FareCalculator.EstimateRoadDistanceKm(straightKm);

        var fare = FareCalculator.CalculateGrabFare(roadKm, durationMins, tier);

        _state.CurrentUser.Location = cleanOrigin;
        _state.CurrentUser.PickupLat = oLat;
        _state.CurrentUser.PickupLng = oLng;
        _state.CurrentUser.Destination = cleanDest;
        _state.CurrentUser.DestLat = dLat;
        _state.CurrentUser.DestLng = dLng;
        _state.CurrentUser.SearchRadiusKm = fare.RecommendedRadiusKm;

        _state.HostedParty.Origin = cleanOrigin;
        _state.HostedParty.OriginLat = oLat;
        _state.HostedParty.OriginLng = oLng;
        _state.HostedParty.Destination = cleanDest;
        _state.HostedParty.DestLat = dLat;
        _state.HostedParty.DestLng = dLng;
        _state.HostedParty.DistanceKm = fare.DistanceKm;
        _state.HostedParty.EstimatedDurationMins = fare.DurationMinutes;
        _state.HostedParty.EstimatedFare = fare.EstimatedTotal;
        _state.HostedParty.SplitFare = fare.SplitFare;
        _state.HostedParty.SeaterTier = tier;
        _state.HostedParty.MaxPassengers = tier;
        _state.HostedParty.ChosenSeat = cleanSeat;
        _state.HostedParty.Passcode = cleanCode;
        _state.HostedParty.LuggageCount = Math.Clamp(luggageCount, 0, 6);
        _state.HostedParty.Preference = string.IsNullOrWhiteSpace(preference) ? "Anyone" : preference.Trim();
        _state.HostedParty.Notes = notes?.Trim() ?? "";

        var newPartyId = (_state.Parties.Max(p => (int?)p.Id) ?? 0) + 1;
        _state.Parties.Insert(0, new RidePartyItem
        {
            Id = newPartyId,
            HostId = _state.CurrentUser.Id,
            HostName = _state.CurrentUser.FullName,
            HostInitials = string.Join("", _state.CurrentUser.FullName.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(w => w[0])).ToUpperInvariant(),
            HostMbti = _state.CurrentUser.Mbti,
            Origin = cleanOrigin,
            OriginLat = oLat,
            OriginLng = oLng,
            Destination = cleanDest,
            DestLat = dLat,
            DestLng = dLng,
            VehicleLabel = $"{tier}-Seater Grab",
            SeaterTier = tier,
            DistanceLabel = "YOUR HOSTED PARTY",
            DistanceMeters = 0,
            BadgeText = "LIVE",
            IsUrgent = true,
            SeatsAvailable = tier - 1,
            EstimatedFare = fare.EstimatedTotal,
            SplitFare = fare.SplitFare,
            DepartureLabel = "Leaving now",
            PartyCode = cleanCode,
            TakenSeats = new List<string> { cleanSeat },
            Preference = _state.HostedParty.Preference,
            Notes = _state.HostedParty.Notes,
            Joined = true,
            MapX = 42,
            MapY = 38
        });

        _state.Activities.Insert(0, new RideActivityItem
        {
            Id = (_state.Activities.Max(a => (int?)a.Id) ?? 500) + 1,
            Title = $"{cleanOrigin} → {cleanDest}",
            VehicleLabel = $"{tier}-Seater Grab • Seat {cleanSeat} • {fare.DistanceKm:0.0} km",
            DateLabel = "Just created",
            Status = "Hosting",
            SplitAmount = fare.SplitFare,
            PartyCode = cleanCode,
            BoardingPin = Random.Shared.Next(1000, 9999).ToString(),
            ThreadId = "jaxsjn12"
        });

        TempData["ToastMessage"] = $"Room {cleanCode} ready! Est. ₱{fare.SplitFare:0}/pax • Finding Wayfriends...";
        return RedirectToAction(nameof(MyParty));
    }

    public IActionResult MyParty()
    {
        var pLat = _state.HostedParty.OriginLat;
        var pLng = _state.HostedParty.OriginLng;
        var radius = _state.CurrentUser.SearchRadiusKm;
        var nearby = BuildEnrichedParties(pLat, pLng, radius, null).Take(8).ToList();

        var straightKm = FareCalculator.CalculateHaversineKm(
            _state.HostedParty.OriginLat, _state.HostedParty.OriginLng,
            _state.HostedParty.DestLat, _state.HostedParty.DestLng);
        var roadKm = FareCalculator.EstimateRoadDistanceKm(straightKm);
        var fare = FareCalculator.CalculateGrabFare(roadKm, null, _state.HostedParty.SeaterTier);

        _state.HostedParty.DistanceKm = fare.DistanceKm;
        _state.HostedParty.EstimatedDurationMins = fare.DurationMinutes;
        _state.HostedParty.EstimatedFare = fare.EstimatedTotal;
        _state.HostedParty.SplitFare = fare.SplitFare;

        ViewBag.NearbyPins = nearby;
        ViewBag.RadiusKm = radius;
        ViewBag.FareEstimate = fare;
        return View(_state.HostedParty);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult HandleRequest(int requestId, string decision)
    {
        var req = _state.HostedParty.Requests.FirstOrDefault(r => r.Id == requestId);
        if (req != null)
        {
            req.Status = decision == "Accept" ? "Accepted" : "Rejected";
            TempData["ToastMessage"] = $"{req.Name} {req.Status.ToLowerInvariant()}";
        }
        return RedirectToAction(nameof(MyParty));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult UpdatePartySettings(string preference, int maxPassengers, string notes)
    {
        _state.HostedParty.Preference = string.IsNullOrWhiteSpace(preference) ? "Anyone" : preference.Trim();
        _state.HostedParty.MaxPassengers = maxPassengers == 6 ? 6 : 4;
        _state.HostedParty.SeaterTier = _state.HostedParty.MaxPassengers;
        _state.HostedParty.Notes = notes?.Trim() ?? "";
        var fare = FareCalculator.CalculateGrabFare(_state.HostedParty.DistanceKm, null, _state.HostedParty.SeaterTier);
        _state.HostedParty.EstimatedFare = fare.EstimatedTotal;
        _state.HostedParty.SplitFare = fare.SplitFare;
        TempData["ToastMessage"] = "Party settings updated";
        return RedirectToAction(nameof(MyParty));
    }

    public IActionResult Activity()
    {
        return View(_state.Activities);
    }

    private void ApplyRouteIfProvided(
        string? pickup,
        double? pickupLat,
        double? pickupLng,
        string? destination,
        double? destLat,
        double? destLng,
        double? radiusKm)
    {
        if (!string.IsNullOrWhiteSpace(pickup))
            _state.CurrentUser.Location = pickup.Trim();
        if (pickupLat.HasValue && pickupLng.HasValue)
        {
            _state.CurrentUser.PickupLat = pickupLat.Value;
            _state.CurrentUser.PickupLng = pickupLng.Value;
        }
        if (!string.IsNullOrWhiteSpace(destination))
            _state.CurrentUser.Destination = destination.Trim();
        if (destLat.HasValue && destLng.HasValue)
        {
            _state.CurrentUser.DestLat = destLat.Value;
            _state.CurrentUser.DestLng = destLng.Value;
        }
        if (radiusKm.HasValue && radiusKm.Value >= 0.5)
            _state.CurrentUser.SearchRadiusKm = Math.Clamp(Math.Round(radiusKm.Value, 1), 0.5, 25.0);
    }

    private List<RidePartyItem> BuildEnrichedParties(double pickupLat, double pickupLng, double radiusKm, string? q)
    {
        var query = _state.Parties.AsEnumerable();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            query = query.Where(p =>
                p.HostName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                p.Destination.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                p.Origin.Contains(term, StringComparison.OrdinalIgnoreCase));
        }

        foreach (var party in _state.Parties)
        {
            var distKm = FareCalculator.CalculateHaversineKm(pickupLat, pickupLng, party.OriginLat, party.OriginLng);
            var meters = (int)Math.Round(distKm * 1000.0);
            party.DistanceMeters = meters;
            party.DistanceLabel = meters == 0
                ? "YOUR HOSTED PARTY"
                : meters < 1000
                    ? $"{meters}M AWAY FROM YOU!"
                    : $"{distKm:0.0}KM AWAY FROM YOU!";
        }

        return query
            .OrderBy(p => p.DistanceMeters <= radiusKm * 1000.0 ? 0 : 1)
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
