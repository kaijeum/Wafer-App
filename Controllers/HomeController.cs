using System.Diagnostics;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Wafer.Data;
using Wafer.Models;
using Wafer.Services;

namespace Wafer.Controllers;

public class HomeController : Controller
{
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly ApplicationDbContext _db;
    private readonly IWebHostEnvironment _env;
    private readonly IConfiguration _config;

    public HomeController(
        UserManager<ApplicationUser> userManager,
        SignInManager<ApplicationUser> signInManager,
        ApplicationDbContext db,
        IWebHostEnvironment env,
        IConfiguration config)
    {
        _userManager = userManager;
        _signInManager = signInManager;
        _db = db;
        _env = env;
        _config = config;
    }

    public async Task<IActionResult> Index()
    {
        var profile = new UserProfileData();
        if (User.Identity?.IsAuthenticated == true)
        {
            var user = await _userManager.GetUserAsync(User);
            if (user == null)
            {
                await _signInManager.SignOutAsync();
                return RedirectToAction(nameof(Index));
            }
            if (user != null)
            {
                var activeSession = await _db.RideSessions
                    .Include(r => r.Participants)
                    .Where(r => (r.Status == "Open" || r.Status == "Matched" || r.Status == "BookingConfirmed" || r.Status == "Boarded") &&
                                (r.HostUserId == user.Id || r.Participants.Any(p => p.PassengerUserId == user.Id && p.Status != "Rejected")))
                    .OrderByDescending(r => r.CreatedAt)
                    .FirstOrDefaultAsync();

                var activeOcc = activeSession != null ? 1 + activeSession.Participants.Count(p => p.Status == "Accepted") : 0;

                profile = new UserProfileData
                {
                    Id = user.Id,
                    FullName = user.FullName,
                    FirstName = user.FullName.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? user.FullName,
                    Handle = user.Handle,
                    Bio = user.Bio,
                    SchoolOrCompany = user.SchoolOrCompany ?? string.Empty,
                    Location = user.Location,
                    PickupLat = user.PickupLat,
                    PickupLng = user.PickupLng,
                    Destination = user.Destination,
                    DestLat = user.DestLat,
                    DestLng = user.DestLng,
                    SearchRadiusKm = user.SearchRadiusKm,
                    HomeAddress = user.HomeAddress,
                    WorkAddress = user.WorkAddress,
                    SavedPlaceAddress = user.SavedPlaceAddress,
                    Mbti = user.Mbti,
                    Zodiac = user.Zodiac,
                    VerificationStatus = user.VerificationStatus,
                    HasSubmittedId = !string.IsNullOrWhiteSpace(user.IdCardImagePath),
                    TrustRating = user.TrustRating,
                    ReviewCount = user.ReviewCount,
                    AvatarUrl = user.AvatarUrl,
                    WalletBalance = user.WalletBalance,
                    TermsAccepted = user.TermsAcceptedAt.HasValue,
                    ActiveRideId = activeSession?.Id,
                    ActivePartyCode = activeSession?.PartyCode,
                    ActiveRideDestination = activeSession?.DestinationHub,
                    ActiveRideStatus = activeSession != null
                        ? WayferTimeHelper.MapRideStage(activeSession.Status, activeOcc, activeSession.SeaterTier).DisplayLabel
                        : null
                };

                ViewBag.OtherWayfriends = await _db.Users
                    .Where(u => u.Id != user.Id)
                    .OrderBy(u => u.FullName)
                    .Select(u => new { u.Id, u.FullName })
                    .Take(20)
                    .ToListAsync();
            }
        }

        return View(profile);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdatePickup(string location, double? pickupLat = null, double? pickupLng = null)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user != null && !string.IsNullOrWhiteSpace(location))
        {
            user.Location = DbStringHelper.Truncate(location, 160);
            if (pickupLat.HasValue && pickupLng.HasValue)
            {
                user.PickupLat = pickupLat.Value;
                user.PickupLng = pickupLng.Value;
            }
            await _userManager.UpdateAsync(user);
            TempData["ToastMessage"] = "Pickup location updated";
        }
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveShortcut(string slot, string address)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user != null)
        {
            var clean = DbStringHelper.Truncate(address, 160);
            switch (slot)
            {
                case "Home":
                    user.HomeAddress = clean;
                    break;
                case "Work":
                    user.WorkAddress = clean;
                    break;
                case "Saved":
                    user.SavedPlaceAddress = clean;
                    break;
            }
            await _userManager.UpdateAsync(user);
            TempData["ToastMessage"] = $"{slot} address saved";
        }
        return RedirectToAction(nameof(Index));
    }

    public IActionResult Privacy() => View();

    public async Task<IActionResult> Terms()
    {
        var u = User.Identity?.IsAuthenticated == true ? await _userManager.GetUserAsync(User) : null;
        ViewBag.NeedsAgreement = u != null && !u.TermsAcceptedAt.HasValue;
        return View();
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
