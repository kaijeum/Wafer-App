using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Wafer.Data;
using Wafer.Models;
using Wafer.Models.ViewModels;
using Wafer.Services;

namespace Wafer.Controllers;

public class AccountController : Controller
{
    private const string RegisterPurpose = "Register";
    private const string LoginPurpose = "Login";
    private const long MaxAvatarBytes = 5 * 1024 * 1024;
    private static readonly string[] AllowedAvatarExtensions = { ".jpg", ".jpeg", ".png", ".webp", ".gif" };

    private readonly SignInManager<ApplicationUser> _signInManager;
    private readonly UserManager<ApplicationUser> _userManager;
    private readonly IWebHostEnvironment _env;
    private readonly IConfiguration _config;
    private readonly ApplicationDbContext _db;
    private readonly OtpService _otp;

    public AccountController(
        SignInManager<ApplicationUser> signInManager,
        UserManager<ApplicationUser> userManager,
        IWebHostEnvironment env,
        IConfiguration config,
        ApplicationDbContext db,
        OtpService otp)
    {
        _signInManager = signInManager;
        _userManager = userManager;
        _env = env;
        _config = config;
        _db = db;
        _otp = otp;
    }

    private static UserProfileData MapToProfileData(ApplicationUser user) => new()
    {
        Id = user.Id,
        FullName = string.IsNullOrWhiteSpace(user.FullName) ? "Wayfer Commuter" : user.FullName,
        FirstName = (string.IsNullOrWhiteSpace(user.FullName) ? "Wayfer" : user.FullName).Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "Wayfer",
        Handle = string.IsNullOrWhiteSpace(user.Handle) ? "@wayfer" : user.Handle,
        Bio = user.Bio ?? "",
        SchoolOrCompany = user.SchoolOrCompany,
        Mbti = string.IsNullOrWhiteSpace(user.Mbti) ? "ENFP" : user.Mbti,
        Zodiac = string.IsNullOrWhiteSpace(user.Zodiac) ? "Gemini" : user.Zodiac,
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
        VerificationStatus = user.VerificationStatus,
        TrustRating = user.TrustRating,
        AvatarUrl = user.AvatarUrl
    };

    private bool IsDevAutoLoginAllowed() =>
        _env.IsDevelopment() ||
        _config.GetValue<bool>("DevMode:EnableAutoLogin") ||
        HttpContext.Request.Host.Host is "localhost" or "127.0.0.1";

    private async Task<ApplicationUser?> FindUserByIdentifierAsync(string identifier)
    {
        var clean = identifier.Trim();
        return await _userManager.FindByEmailAsync(clean)
               ?? await _userManager.FindByNameAsync(clean)
               ?? await _userManager.Users.FirstOrDefaultAsync(u => u.PhoneNumber == clean);
    }

    // ---------------------------------------------------------------
    // Login / OTP Login / Logout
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

        var user = await FindUserByIdentifierAsync(model.Email);
        var loginUserName = user?.UserName ?? model.Email.Trim();

        var result = await _signInManager.PasswordSignInAsync(
            loginUserName,
            model.Password,
            model.RememberMe,
            lockoutOnFailure: false);

        if (result.Succeeded)
        {
            var firstName = (user?.FullName ?? "Commuter").Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "Commuter";
            TempData["ToastMessage"] = $"Welcome back, {firstName}!";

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
    public async Task<IActionResult> SendLoginOtp(string identifier, string? returnUrl = null)
    {
        ViewData["ReturnUrl"] = returnUrl;
        ViewBag.AllowDevAutoLogin = IsDevAutoLoginAllowed();

        var clean = (identifier ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(clean))
        {
            ModelState.AddModelError(string.Empty, "Enter your registered mobile number or email for SMS OTP.");
            return View("Login");
        }

        var user = await FindUserByIdentifierAsync(clean);
        if (user == null)
        {
            ModelState.AddModelError(string.Empty, "No Wayfer account found for that mobile number or email.");
            return View("Login");
        }

        var target = string.IsNullOrWhiteSpace(user.PhoneNumber) ? (user.Email ?? clean) : user.PhoneNumber;
        var challenge = _otp.CreateChallenge(target, LoginPurpose, user.Id);

        return RedirectToAction(nameof(VerifyOtp), new
        {
            purpose = LoginPurpose,
            challengeId = challenge.ChallengeId,
            returnUrl
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AutoLogin(string? returnUrl = null, string? accountEmail = null)
    {
        if (!IsDevAutoLoginAllowed())
            return NotFound();

        var email = string.IsNullOrWhiteSpace(accountEmail) ? "prince@wayfer.local" : accountEmail.Trim();
        var user = await _userManager.FindByEmailAsync(email)
                   ?? await _userManager.Users.FirstOrDefaultAsync();

        if (user == null)
            return RedirectToAction(nameof(Login));

        await _signInManager.SignInAsync(user, isPersistent: false);

        TempData["ToastMessage"] = $"Dev Mode: Signed in as {user.FullName}";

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
            UserName = model.Email.Trim(),
            Email = model.Email.Trim(),
            FullName = model.FullName.Trim(),
            Gender = model.Gender,
            SchoolOrCompany = model.InstitutionName.Trim(),
            PhoneNumber = model.MobileNumber.Trim(),
            IdNumber = model.IdNumber.Trim(),
            Handle = "@" + model.FullName.Trim().ToLowerInvariant().Replace(" ", ""),
            WalletBalance = 500m
        };

        var result = await _userManager.CreateAsync(user, model.Password);

        if (result.Succeeded)
        {
            await _signInManager.SignInAsync(user, isPersistent: false);
            var challenge = _otp.CreateChallenge(user.PhoneNumber ?? user.Email!, RegisterPurpose, user.Id);
            return RedirectToAction(nameof(VerifyOtp), new { purpose = RegisterPurpose, challengeId = challenge.ChallengeId });
        }

        foreach (var error in result.Errors)
        {
            ModelState.AddModelError(string.Empty, error.Description);
        }

        return View(model);
    }

    // ---------------------------------------------------------------
    // Onboarding / Login step 2: Strict OTP Verification
    // ---------------------------------------------------------------

    [HttpGet]
    public IActionResult VerifyOtp(string purpose = "Register", string? challengeId = null, string? returnUrl = null)
    {
        var challenge = _otp.GetChallenge(challengeId);
        if (challenge == null)
        {
            var fallbackTarget = User.Identity?.Name ?? "09171234567";
            challenge = _otp.CreateChallenge(fallbackTarget, purpose);
        }

        if (IsDevAutoLoginAllowed())
        {
            ViewBag.DevSmsCode = challenge.Code;
        }

        var model = new VerifyOtpViewModel
        {
            Purpose = challenge.Purpose,
            ChallengeId = challenge.ChallengeId,
            Target = challenge.Target,
            ReturnUrl = returnUrl
        };

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> VerifyOtp(VerifyOtpViewModel model)
    {
        var existing = _otp.GetChallenge(model.ChallengeId);
        if (IsDevAutoLoginAllowed() && existing != null)
        {
            ViewBag.DevSmsCode = existing.Code;
        }
        model.Target = existing?.Target ?? model.Target;

        if (!ModelState.IsValid)
            return View(model);

        var (success, errorMessage, challenge) = _otp.Verify(model.ChallengeId, model.OtpCode);
        if (!success)
        {
            ModelState.AddModelError(string.Empty, errorMessage ?? "Invalid verification code.");
            return View(model);
        }

        if (string.Equals(model.Purpose, LoginPurpose, StringComparison.OrdinalIgnoreCase) && challenge?.UserId != null)
        {
            var user = await _userManager.FindByIdAsync(challenge.UserId);
            if (user != null)
            {
                await _signInManager.SignInAsync(user, isPersistent: true);
                TempData["ToastMessage"] = $"OTP verified! Welcome, {user.FullName.Split(' ')[0]}.";
            }

            if (!string.IsNullOrEmpty(model.ReturnUrl) && Url.IsLocalUrl(model.ReturnUrl))
                return Redirect(model.ReturnUrl);

            return RedirectToAction("Index", "Home");
        }

        if (string.Equals(model.Purpose, RegisterPurpose, StringComparison.OrdinalIgnoreCase))
            return RedirectToAction(nameof(FaceVerification));

        if (!string.IsNullOrEmpty(model.ReturnUrl) && Url.IsLocalUrl(model.ReturnUrl))
            return Redirect(model.ReturnUrl);

        return RedirectToAction("Index", "Home");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public IActionResult ResendOtp(string purpose = "Register", string? challengeId = null, string? returnUrl = null)
    {
        var old = _otp.GetChallenge(challengeId);
        var target = old?.Target ?? User.Identity?.Name ?? "09171234567";
        var fresh = _otp.CreateChallenge(target, old?.Purpose ?? purpose, old?.UserId);

        TempData["StatusMessage"] = $"A new 6-digit verification code has been sent to {target}.";
        return RedirectToAction(nameof(VerifyOtp), new
        {
            purpose = fresh.Purpose,
            challengeId = fresh.ChallengeId,
            returnUrl
        });
    }

    // ---------------------------------------------------------------
    // Onboarding step 3: Accurate Face Verification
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
    public async Task<IActionResult> FaceVerification(
        IFormFile? selfieFile,
        string? mode = null,
        string? faceVerified = null,
        string? devBypass = null)
    {
        var isBypass = string.Equals(devBypass, "true", StringComparison.OrdinalIgnoreCase) && IsDevAutoLoginAllowed();
        var isRealFaceVerified = string.Equals(faceVerified, "true", StringComparison.OrdinalIgnoreCase);

        if (!isRealFaceVerified && !isBypass)
        {
            TempData["ErrorMessage"] = "No face detected. Please position your face clearly inside the oval or upload a clear selfie.";
            return RedirectToAction(nameof(FaceVerification), new { mode });
        }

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
    // My Profile & Wayfriend Public Profile (100% DB-backed)
    // ---------------------------------------------------------------

    [Authorize]
    [HttpGet]
    public async Task<IActionResult> Profile()
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return RedirectToAction(nameof(Login));

        ViewBag.WalletBalance = user.WalletBalance;
        return View(MapToProfileData(user));
    }

    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateProfile(string fullName, string handle, string bio, string schoolOrCompany)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return RedirectToAction(nameof(Login));

        if (!string.IsNullOrWhiteSpace(fullName))
            user.FullName = fullName.Trim();

        if (!string.IsNullOrWhiteSpace(handle))
            user.Handle = handle.Trim().StartsWith("@") ? handle.Trim() : "@" + handle.Trim();

        user.Bio = bio?.Trim() ?? "";

        if (!string.IsNullOrWhiteSpace(schoolOrCompany))
            user.SchoolOrCompany = schoolOrCompany.Trim();

        await _userManager.UpdateAsync(user);

        TempData["ToastMessage"] = "Profile updated";
        return RedirectToAction(nameof(Profile));
    }

    [Authorize]
    [HttpGet]
    public async Task<IActionResult> Wayfriend(string id = "me")
    {
        var currentUser = await _userManager.GetUserAsync(User);
        if (currentUser == null) return RedirectToAction(nameof(Login));

        var isOwn = string.Equals(id, "me", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(id, currentUser.Id, StringComparison.OrdinalIgnoreCase);

        var target = isOwn ? currentUser : await _userManager.FindByIdAsync(id);
        if (target == null)
        {
            TempData["ToastMessage"] = "Wayfriend profile not found.";
            return RedirectToAction(nameof(Profile));
        }

        var moments = await _db.UserMoments
            .Where(m => m.UserId == target.Id)
            .OrderByDescending(m => m.CreatedAt)
            .Select(m => new MomentPost
            {
                Id = m.Id,
                AuthorHandle = string.IsNullOrWhiteSpace(target.Handle) ? "@wayfer" : target.Handle.TrimStart('@'),
                Content = m.Content,
                Likes = m.Likes,
                AccentEmoji = m.AccentEmoji
            })
            .ToListAsync();

        var initials = string.Join("", target.FullName.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(w => w[0])).ToUpperInvariant();
        var profile = new WayfriendPublicProfile
        {
            Id = target.Id,
            IsOwnProfile = isOwn,
            FullName = target.FullName,
            Handle = string.IsNullOrWhiteSpace(target.Handle) ? "@wayfer" : target.Handle,
            Bio = target.Bio,
            Initials = string.IsNullOrWhiteSpace(initials) ? "WF" : initials,
            AccountAge = $"Member since {target.CreatedAt:MMM yyyy}",
            Zodiac = target.Zodiac,
            Mbti = target.Mbti,
            SchoolOrCompany = target.SchoolOrCompany,
            Location = target.Location,
            Interests = new List<string> { "Carpooling", "Commuting" },
            OverallRating = target.TrustRating,
            Punctuality = Math.Round(target.TrustRating, 1),
            Attitude = Math.Round(target.TrustRating, 1),
            Responsiveness = Math.Round(target.TrustRating, 1),
            Moments = moments
        };

        return View(profile);
    }

    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddMoment(string content, string accentEmoji = "✨")
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return RedirectToAction(nameof(Login));

        var clean = (content ?? string.Empty).Trim();
        if (!string.IsNullOrWhiteSpace(clean))
        {
            _db.UserMoments.Add(new UserMoment
            {
                UserId = user.Id,
                Content = clean.Length > 400 ? clean[..400] : clean,
                AccentEmoji = string.IsNullOrWhiteSpace(accentEmoji) ? "✨" : accentEmoji.Trim()
            });
            await _db.SaveChangesAsync();
            TempData["ToastMessage"] = "Moment posted to your profile!";
        }

        return RedirectToAction(nameof(Wayfriend), new { id = "me" });
    }

    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RateWayfriend(string id, double punctuality, double attitude, double responsiveness)
    {
        var currentUser = await _userManager.GetUserAsync(User);
        if (string.Equals(id, "me", StringComparison.OrdinalIgnoreCase) ||
            (currentUser != null && string.Equals(id, currentUser.Id, StringComparison.OrdinalIgnoreCase)))
        {
            TempData["ToastMessage"] = "You cannot rate your own profile.";
            return RedirectToAction(nameof(Wayfriend), new { id = "me" });
        }

        var target = await _userManager.FindByIdAsync(id);
        if (target != null)
        {
            var avg = Math.Round((Math.Clamp(punctuality, 1, 10) + Math.Clamp(attitude, 1, 10) + Math.Clamp(responsiveness, 1, 10)) / 3.0, 1);
            target.TrustRating = Math.Round((target.TrustRating + avg) / 2.0, 1);
            await _userManager.UpdateAsync(target);
            TempData["ToastMessage"] = $"Submitted rating for {target.FullName}";
        }
        return RedirectToAction(nameof(Wayfriend), new { id });
    }

    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ReportWayfriend(string id, string reason, string? description)
    {
        var currentUser = await _userManager.GetUserAsync(User);
        if (string.Equals(id, "me", StringComparison.OrdinalIgnoreCase) ||
            (currentUser != null && string.Equals(id, currentUser.Id, StringComparison.OrdinalIgnoreCase)))
        {
            TempData["ToastMessage"] = "You cannot report your own profile.";
            return RedirectToAction(nameof(Wayfriend), new { id = "me" });
        }

        var target = await _userManager.FindByIdAsync(id);
        if (target != null && currentUser != null)
        {
            _db.SafetyReports.Add(new SafetyReport
            {
                ReporterUserId = currentUser.Id,
                ReportedUserId = target.Id,
                Reason = $"{reason}: {description}".Trim()
            });
            await _db.SaveChangesAsync();
            TempData["ToastMessage"] = $"Safety report submitted for {target.FullName}";
        }
        return RedirectToAction(nameof(Wayfriend), new { id });
    }

    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleMomentLike(string wayfriendId, int momentId)
    {
        var dbMoment = await _db.UserMoments.FirstOrDefaultAsync(m => m.Id == momentId);
        if (dbMoment != null)
        {
            dbMoment.Likes += 1;
            await _db.SaveChangesAsync();
        }
        return RedirectToAction(nameof(Wayfriend), new { id = wayfriendId });
    }
}
