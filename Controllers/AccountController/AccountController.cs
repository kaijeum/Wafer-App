using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Wafer.Models;
using Wafer.Models.ViewModels;
using Wafer.Services;

namespace Wafer.Controllers;

public class AccountController : Controller
{
    private const string RegisterPurpose = "Register";
    private const long MaxAvatarBytes = 5 * 1024 * 1024;
    private static readonly string[] AllowedAvatarExtensions = { ".jpg", ".jpeg", ".png", ".webp", ".gif" };

    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IWebHostEnvironment _env;
    private readonly IConfiguration _config;
    private readonly WaferAppState _state;

    public AccountController(
        SignInManager<ApplicationUser> signInManager,
        UserManager<ApplicationUser> userManager,
        IWebHostEnvironment env,
        IConfiguration config,
        WaferAppState state)
    {
        _signInManager = signInManager;
        _userManager = userManager;
        _env = env;
        _config = config;
        _state = state;
    }

    private bool IsDevAutoLoginAllowed() =>
        _env.IsDevelopment() ||
        _config.GetValue<bool>("DevMode:EnableAutoLogin") ||
        HttpContext.Request.Host.Host is "localhost" or "127.0.0.1";

    // ---------------------------------------------------------------
    // Login / Logout
    // ---------------------------------------------------------------

    [HttpGet]
    public IActionResult Login(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true)
            return RedirectToAction("Index", "Home");

        ViewData["ReturnUrl"] = returnUrl;
        ViewBag.AllowDevAutoLogin = IsDevAutoLoginAllowed();
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginViewModel model, string? returnUrl = null)
    {
        ViewData["ReturnUrl"] = returnUrl;
        ViewBag.AllowDevAutoLogin = IsDevAutoLoginAllowed();

        if (!ModelState.IsValid)
            return View(model);

        var identifier = model.Email.Trim();
        var user = await _userManager.FindByEmailAsync(identifier)
                   ?? await _userManager.FindByNameAsync(identifier)
                   ?? await _userManager.Users.FirstOrDefaultAsync(u => u.PhoneNumber == identifier);

        var loginUserName = user?.UserName ?? identifier;
        var result = await _signInManager.PasswordSignInAsync(
            loginUserName,
            model.Password,
            model.RememberMe,
            lockoutOnFailure: false);

        if (result.Succeeded)
        {
            if (user != null && !string.IsNullOrWhiteSpace(user.FullName))
            {
                _state.CurrentUser.FullName = user.FullName;
                _state.CurrentUser.FirstName = user.FullName.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? user.FullName;
                if (!string.IsNullOrWhiteSpace(user.SchoolOrCompany))
                    _state.CurrentUser.SchoolOrCompany = user.SchoolOrCompany;
            }

            TempData["ToastMessage"] = $"Welcome back, {_state.CurrentUser.FirstName}!";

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
    public async Task<IActionResult> AutoLogin(string? returnUrl = null)
    {
        if (!IsDevAutoLoginAllowed())
            return NotFound();

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, "dev-user-1"),
            new(ClaimTypes.Name, "Prince Lee"),
            new(ClaimTypes.Email, "prince@wafer.local")
        };

        var identity = new ClaimsIdentity(claims, IdentityConstants.ApplicationScheme);
        var principal = new ClaimsPrincipal(identity);

        await HttpContext.SignInAsync(
            IdentityConstants.ApplicationScheme,
            principal,
            new AuthenticationProperties { IsPersistent = false });

        TempData["ToastMessage"] = "Auto-logged in via Dev Mode";

        if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
            return Redirect(returnUrl);

        return RedirectToAction("Index", "Home");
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
    public IActionResult FaceVerification(string? mode = null)
    {
        ViewBag.Mode = mode ?? "onboarding";
        ViewBag.AllowDevAutoLogin = IsDevAutoLoginAllowed();
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> FaceVerification(IFormFile? selfieFile, string? mode = null)
    {
        _state.CurrentUser.VerificationStatus = "Verified";
        var user = await _userManager.GetUserAsync(User);
        if (user != null)
        {
            user.VerificationStatus = "Verified";
            await _userManager.UpdateAsync(user);
        }

        TempData["ToastMessage"] = "Face verification complete!";
        if (string.Equals(mode, "verify", StringComparison.OrdinalIgnoreCase))
            return RedirectToAction(nameof(Profile));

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

    // ---------------------------------------------------------------
    // My Profile & Wayfriend Public Profile
    // ---------------------------------------------------------------

    [Authorize]
    [HttpGet]
    public IActionResult Profile()
    {
        return View(_state.CurrentUser);
    }

    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult UpdateProfile(string fullName, string handle, string bio, string schoolOrCompany)
    {
        if (!string.IsNullOrWhiteSpace(fullName))
        {
            _state.CurrentUser.FullName = fullName.Trim();
            _state.CurrentUser.FirstName = _state.CurrentUser.FullName.Split(' ')[0];
        }
        if (!string.IsNullOrWhiteSpace(handle))
            _state.CurrentUser.Handle = handle.Trim().StartsWith("@") ? handle.Trim() : "@" + handle.Trim();
        _state.CurrentUser.Bio = bio?.Trim() ?? "";
        if (!string.IsNullOrWhiteSpace(schoolOrCompany))
            _state.CurrentUser.SchoolOrCompany = schoolOrCompany.Trim();

        TempData["ToastMessage"] = "Profile updated";
        return RedirectToAction(nameof(Profile));
    }

    [Authorize]
    [HttpGet]
    public IActionResult Wayfriend(string id = "lovely")
    {
        if (!_state.Wayfriends.TryGetValue(id, out var profile))
            profile = _state.Wayfriends["lovely"];
        return View(profile);
    }

    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult RateWayfriend(string id, double punctuality, double attitude, double responsiveness)
    {
        if (_state.Wayfriends.TryGetValue(id, out var profile))
        {
            profile.Punctuality = Math.Round((profile.Punctuality + Math.Clamp(punctuality, 1, 10)) / 2.0, 1);
            profile.Attitude = Math.Round((profile.Attitude + Math.Clamp(attitude, 1, 10)) / 2.0, 1);
            profile.Responsiveness = Math.Round((profile.Responsiveness + Math.Clamp(responsiveness, 1, 10)) / 2.0, 1);
            profile.OverallRating = Math.Round((profile.Punctuality + profile.Attitude + profile.Responsiveness) / 3.0, 1);
            TempData["ToastMessage"] = $"Submitted rating for {profile.FullName}";
        }
        return RedirectToAction(nameof(Wayfriend), new { id });
    }

    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult ReportWayfriend(string id, string reason, string? description)
    {
        if (_state.Wayfriends.TryGetValue(id, out var profile))
        {
            _state.SafetyReportsLog.Add($"{profile.FullName}: {reason} - {description}");
            TempData["ToastMessage"] = $"Safety report submitted for {profile.FullName}";
        }
        return RedirectToAction(nameof(Wayfriend), new { id });
    }

    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult ToggleMomentLike(string wayfriendId, int momentId)
    {
        if (_state.Wayfriends.TryGetValue(wayfriendId, out var profile))
        {
            var post = profile.Moments.FirstOrDefault(m => m.Id == momentId);
            if (post != null)
            {
                post.IsLiked = !post.IsLiked;
                post.Likes += post.IsLiked ? 1 : -1;
            }
        }
        return RedirectToAction(nameof(Wayfriend), new { id = wayfriendId });
    }
}
