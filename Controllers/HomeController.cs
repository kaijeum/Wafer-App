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
                profile = new UserProfileData
                {
                    Id = user.Id,
                    FullName = user.FullName,
                    FirstName = user.FullName.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? user.FullName,
                    Handle = user.Handle,
                    Bio = user.Bio,
                    SchoolOrCompany = user.SchoolOrCompany,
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
                    TrustRating = user.TrustRating,
                    AvatarUrl = user.AvatarUrl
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

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
