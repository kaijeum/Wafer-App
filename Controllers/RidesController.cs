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

    public IActionResult Discover(string? q = null, int? selectedId = null)
    {
        var parties = _state.Parties.AsEnumerable();
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = q.Trim();
            parties = parties.Where(p =>
                p.HostName.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                p.Destination.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                p.Origin.Contains(term, StringComparison.OrdinalIgnoreCase));
        }

        var list = parties.ToList();
        ViewBag.SearchQuery = q ?? "";
        ViewBag.SelectedParty = list.FirstOrDefault(p => p.Id == selectedId) ?? list.FirstOrDefault();
        ViewBag.Pickup = _state.CurrentUser.Location;
        return View(list);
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
                    Id = _state.Activities.Max(a => a.Id) + 1,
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
        string notes)
    {
        var tier = seaterTier == 6 ? 6 : 4;
        var cleanOrigin = string.IsNullOrWhiteSpace(origin) ? _state.CurrentUser.Location : origin.Trim();
        var cleanDest = string.IsNullOrWhiteSpace(destination) ? "Sampaloc, Manila" : destination.Trim();
        var cleanSeat = string.IsNullOrWhiteSpace(chosenSeat) ? "L2" : chosenSeat.Trim();
        var cleanCode = string.IsNullOrWhiteSpace(passcode) ? "PXYNH2D12" : passcode.Trim().ToUpperInvariant();

        _state.HostedParty.Origin = cleanOrigin;
        _state.HostedParty.Destination = cleanDest;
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
            HostInitials = "PL",
            HostMbti = _state.CurrentUser.Mbti,
            Origin = cleanOrigin,
            Destination = cleanDest,
            VehicleLabel = $"{tier}-Seater Grab",
            SeaterTier = tier,
            DistanceLabel = "YOUR HOSTED PARTY",
            DistanceMeters = 0,
            BadgeText = "LIVE",
            IsUrgent = true,
            SeatsAvailable = tier - 1,
            EstimatedFare = tier == 6 ? 320m : 220m,
            SplitFare = tier == 6 ? 80m : 75m,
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
            VehicleLabel = $"{tier}-Seater Grab • Seat {cleanSeat}",
            DateLabel = "Just created",
            Status = "Hosting",
            SplitAmount = tier == 6 ? 80m : 75m,
            PartyCode = cleanCode,
            BoardingPin = Random.Shared.Next(1000, 9999).ToString(),
            ThreadId = "jaxsjn12"
        });

        TempData["ToastMessage"] = $"Room {cleanCode} ready! Finding Wayfriends...";
        return RedirectToAction(nameof(MyParty));
    }

    public IActionResult MyParty()
    {
        ViewBag.NearbyPins = _state.Parties.Take(5).ToList();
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
        TempData["ToastMessage"] = "Party settings updated";
        return RedirectToAction(nameof(MyParty));
    }

    public IActionResult Activity()
    {
        return View(_state.Activities);
    }
}
