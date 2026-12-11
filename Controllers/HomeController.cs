using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Wafer.Models;
using Wafer.Services;

namespace Wafer.Controllers;

public class HomeController : Controller
{
    private readonly WaferAppState _state;

    public HomeController(WaferAppState state)
    {
        _state = state;
    }

    [Microsoft.AspNetCore.Authorization.Authorize]
    public IActionResult ChatTest() => View();

    public IActionResult Index()
    {
        return View(_state.CurrentUser);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult UpdatePickup(string location)
    {
        if (!string.IsNullOrWhiteSpace(location))
        {
            _state.CurrentUser.Location = location.Trim();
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
