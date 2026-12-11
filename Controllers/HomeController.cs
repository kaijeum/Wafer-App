using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Wafer.Models;
using Wafer.Services;

namespace Wafer.Controllers;

public class HomeController : Controller
{
    private readonly WaferAppState _state;
    private readonly IWebHostEnvironment _env;
    private readonly IConfiguration _config;

    public HomeController(WaferAppState state, IWebHostEnvironment env, IConfiguration config)
    {
        _state = state;
        _env = env;
        _config = config;
    }

    [Microsoft.AspNetCore.Authorization.Authorize]
    public IActionResult ChatTest() => View();

    public IActionResult Index()
    {
        ViewBag.AllowDevAutoLogin =
            _env.IsDevelopment() ||
            _config.GetValue<bool>("DevMode:EnableAutoLogin") ||
            HttpContext.Request.Host.Host is "localhost" or "127.0.0.1";

        return View(_state.CurrentUser);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult UpdatePickup(string location, double? pickupLat = null, double? pickupLng = null)
    {
        if (!string.IsNullOrWhiteSpace(location))
        {
            var clean = location.Trim();
            _state.CurrentUser.Location = clean;
            _state.HostedParty.Origin = clean;
            if (pickupLat.HasValue && pickupLng.HasValue)
            {
                _state.CurrentUser.PickupLat = pickupLat.Value;
                _state.CurrentUser.PickupLng = pickupLng.Value;
                _state.HostedParty.OriginLat = pickupLat.Value;
                _state.HostedParty.OriginLng = pickupLng.Value;
            }
            TempData["ToastMessage"] = "Pickup location updated";
        }
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult SaveShortcut(string slot, string address)
    {
        var clean = address?.Trim() ?? string.Empty;
        switch (slot)
        {
            case "Home":
                _state.CurrentUser.HomeAddress = clean;
                break;
            case "Work":
                _state.CurrentUser.WorkAddress = clean;
                break;
            case "Saved":
                _state.CurrentUser.SavedPlaceAddress = clean;
                break;
        }

        TempData["ToastMessage"] = $"{slot} address saved";
        return RedirectToAction(nameof(Index));
    }

    public IActionResult Privacy()
    {
        return View();
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
