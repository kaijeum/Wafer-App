using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Wafer.Models;
using Wafer.Models.ViewModels;

namespace Wafer.Controllers;

public class AccountController : Controller
{
    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly UserManager<ApplicationUser> _userManager;

    public AccountController(
        SignInManager<ApplicationUser> signInManager,
        UserManager<ApplicationUser> userManager)
    {
        _signInManager = signInManager;
        _userManager = userManager;
    }

    [HttpGet]
    public IActionResult Login(string? returnUrl = null)
    {
        ViewData["ReturnUrl"] = returnUrl;
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginViewModel model, string? returnUrl = null)
    {
        if (!ModelState.IsValid)
            return View(model);

        var result = await _signInManager.PasswordSignInAsync(
            model.Email,
            model.Password,
            model.RememberMe,
            lockoutOnFailure: false);

        if (result.Succeeded)
        {
            if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
                return Redirect(returnUrl);

            return RedirectToAction("Index", "Home");
        }

        // Matches QA Test Case TC-02 expected error message
        ModelState.AddModelError(string.Empty, "Invalid credentials");
        return View(model);
    }

    [HttpGet]
    public IActionResult Register()
    {
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(RegisterViewModel model)
    {
        if (!ModelState.IsValid)
            return View(model);

        var user = new ApplicationUser
        {
            UserName = model.Email,
            Email = model.Email,
            PhoneNumber = model.MobileNumber
        };

        var result = await _userManager.CreateAsync(user, model.Password);

        if (result.Succeeded)
        {
            await _signInManager.SignInAsync(user, isPersistent: false);
            return RedirectToAction(nameof(FaceVerification));
        }

        foreach (var error in result.Errors)
        {
            ModelState.AddModelError(string.Empty, error.Description);
        }

        return View(model);
    }

    [HttpGet]
    public IActionResult FaceVerification()
    {
        return View();
    }

    [HttpGet]
    public IActionResult ProfileSetup()
    {
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ProfileSetup(ProfileSetupViewModel model)
    {
        if (!ModelState.IsValid)
            return View(model);

        var user = await _userManager.GetUserAsync(User);
        if (user != null)
        {
            // Uncomment once these properties are added to Models/ApplicationUser.cs:
            // user.BirthDate = model.BirthDate;
            // user.Gender = model.Gender;
            // user.Age = model.Age;
            // user.Classification = model.Classification;
            await _userManager.UpdateAsync(user);
        }

        return RedirectToAction(nameof(ProfilePicture));
    }

    [HttpGet]
    public IActionResult ProfilePicture()
    {
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ProfilePicture(ProfilePictureViewModel model)
    {
        if (!ModelState.IsValid)
            return View(model);

        string? avatarUrl = null;
        if (model.AvatarFile != null && model.AvatarFile.Length > 0)
        {
            var uploadsFolder = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "uploads");
            Directory.CreateDirectory(uploadsFolder);

            var uniqueFileName = $"{Guid.NewGuid()}{Path.GetExtension(model.AvatarFile.FileName)}";
            var filePath = Path.Combine(uploadsFolder, uniqueFileName);

            using var stream = new FileStream(filePath, FileMode.Create);
            await model.AvatarFile.CopyToAsync(stream);

            avatarUrl = $"/uploads/{uniqueFileName}";
        }

        var user = await _userManager.GetUserAsync(User);
        if (user != null)
        {
            // Uncomment/adjust to match the properties in Models/ApplicationUser.cs:
            // user.FullName = $"{model.FirstName} {model.LastName}";
            // if (avatarUrl != null) user.AvatarUrl = avatarUrl;
            await _userManager.UpdateAsync(user);
        }

        return RedirectToAction("Index", "Home");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await _signInManager.SignOutAsync();
        return RedirectToAction("Login", "Account");
    }
}