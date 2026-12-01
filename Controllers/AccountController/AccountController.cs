using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Wafer.Models;
using Wafer.Models.ViewModels;

namespace Wafer.Controllers;

public class AccountController : Controller
{
    private const string RegisterPurpose = "Register";
    private const long MaxAvatarBytes = 5 * 1024 * 1024;
    private static readonly string[] AllowedAvatarExtensions = { ".jpg", ".jpeg", ".png", ".webp", ".gif" };

    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly UserManager<ApplicationUser> _userManager;

    public AccountController(
        SignInManager<ApplicationUser> signInManager,
        UserManager<ApplicationUser> userManager)
    {
        _signInManager = signInManager;
        _userManager = userManager;
    }

    // ---------------------------------------------------------------
    // Login / Logout
    // ---------------------------------------------------------------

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

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await _signInManager.SignOutAsync();
        return RedirectToAction("Login", "Account");
    }

    // ---------------------------------------------------------------
    // Onboarding step 1: Register
    // ---------------------------------------------------------------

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
            FullName = model.FullName,
            Gender = model.Gender,
            SchoolOrCompany = model.InstitutionName,
            PhoneNumber = model.MobileNumber,
            IdNumber = model.IdNumber
        };

        var result = await _userManager.CreateAsync(user, model.Password);

        if (result.Succeeded)
        {
            await _signInManager.SignInAsync(user, isPersistent: false);
            return RedirectToAction(nameof(VerifyOtp), new { purpose = RegisterPurpose });
        }

        foreach (var error in result.Errors)
        {
            ModelState.AddModelError(string.Empty, error.Description);
        }

        return View(model);
    }

    // ---------------------------------------------------------------
    // Onboarding step 2: OTP verification (prototype: any 6-digit code)
    // ---------------------------------------------------------------

    [HttpGet]
    public IActionResult VerifyOtp(string purpose = "Register", string? returnUrl = null)
    {
        var model = new VerifyOtpViewModel
        {
            Purpose = purpose,
            ReturnUrl = returnUrl
        };

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult VerifyOtp(VerifyOtpViewModel model)
    {
        if (!ModelState.IsValid)
            return View(model);

        // Prototype: any 6-digit code is accepted (format enforced by the ViewModel).
        if (string.Equals(model.Purpose, RegisterPurpose, StringComparison.OrdinalIgnoreCase))
            return RedirectToAction(nameof(FaceVerification));

        if (!string.IsNullOrEmpty(model.ReturnUrl) && Url.IsLocalUrl(model.ReturnUrl))
            return Redirect(model.ReturnUrl);

        return RedirectToAction("Index", "Home");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult ResendOtp(string purpose = "Register", string? returnUrl = null)
    {
        // Prototype: no SMS is actually sent.
        TempData["StatusMessage"] = "A new 6-digit verification code has been sent.";
        return RedirectToAction(nameof(VerifyOtp), new { purpose, returnUrl });
    }

    // ---------------------------------------------------------------
    // Onboarding step 3: Face verification
    // ---------------------------------------------------------------

    [HttpGet]
    public IActionResult FaceVerification()
    {
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult FaceVerification(IFormFile? selfieFile)
    {
        // Prototype: the selfie is optional and is not stored or analysed.
        // Plug real face matching / storage in here later.
        return RedirectToAction(nameof(ProfileSetup));
    }

    // ---------------------------------------------------------------
    // Onboarding step 4: Profile setup
    // ---------------------------------------------------------------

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
        if (user == null)
            return RedirectToAction(nameof(Login));

        user.BirthDate = model.BirthDate;
        user.Gender = model.Gender;
        user.Age = model.Age;
        user.Classification = model.Classification;

        var result = await _userManager.UpdateAsync(user);
        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
            {
                ModelState.AddModelError(string.Empty, error.Description);
            }

            return View(model);
        }

        return RedirectToAction(nameof(ProfilePicture));
    }

    // ---------------------------------------------------------------
    // Onboarding step 5: Profile picture
    // ---------------------------------------------------------------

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

        var user = await _userManager.GetUserAsync(User);
        if (user == null)
            return RedirectToAction(nameof(Login));

        string? avatarUrl = null;
        if (model.AvatarFile != null && model.AvatarFile.Length > 0)
        {
            var extension = Path.GetExtension(model.AvatarFile.FileName).ToLowerInvariant();

            if (!AllowedAvatarExtensions.Contains(extension))
            {
                ModelState.AddModelError(nameof(model.AvatarFile), "Please upload a JPG, PNG, WEBP or GIF image.");
                return View(model);
            }

            if (model.AvatarFile.Length > MaxAvatarBytes)
            {
                ModelState.AddModelError(nameof(model.AvatarFile), "Profile picture must be 5 MB or smaller.");
                return View(model);
            }

            var uploadsFolder = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "uploads");
            Directory.CreateDirectory(uploadsFolder);

            var uniqueFileName = $"{Guid.NewGuid()}{extension}";
            var filePath = Path.Combine(uploadsFolder, uniqueFileName);

            await using (var stream = new FileStream(filePath, FileMode.Create))
            {
                await model.AvatarFile.CopyToAsync(stream);
            }

            avatarUrl = $"/uploads/{uniqueFileName}";
        }

        user.FullName = $"{model.FirstName} {model.LastName}".Trim();
        if (avatarUrl != null)
            user.AvatarUrl = avatarUrl;

        var result = await _userManager.UpdateAsync(user);
        if (!result.Succeeded)
        {
            foreach (var error in result.Errors)
            {
                ModelState.AddModelError(string.Empty, error.Description);
            }

            return View(model);
        }

        return RedirectToAction("Index", "Home");
    }
}
