using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Wafer.Data;
using Wafer.Hubs;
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
    private readonly EmailService _email;
    private readonly IHubContext<RideHub> _hub;

    public AccountController(
        SignInManager<ApplicationUser> signInManager,
        UserManager<ApplicationUser> userManager,
        IWebHostEnvironment env,
        IConfiguration config,
        ApplicationDbContext db,
        OtpService otp,
        EmailService email,
        IHubContext<RideHub> hub)
    {
        _signInManager = signInManager;
        _userManager = userManager;
        _env = env;
        _config = config;
        _db = db;
        _otp = otp;
        _email = email;
        _hub = hub;
    }

    private static readonly string[] AllowedIdExtensions = { ".jpg", ".jpeg", ".png", ".webp", ".pdf" };

    private static UserProfileData MapToProfileData(ApplicationUser user) => new()
    {
        Id = user.Id,
        FullName = string.IsNullOrWhiteSpace(user.FullName) ? "Wayfer Commuter" : user.FullName,
        FirstName = (string.IsNullOrWhiteSpace(user.FullName) ? "Wayfer" : user.FullName).Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "Wayfer",
        Handle = user.Handle ?? string.Empty,
        Bio = user.Bio ?? "",
        SchoolOrCompany = user.SchoolOrCompany ?? string.Empty,
        Mbti = user.Mbti ?? string.Empty,
        GenderPreference = string.IsNullOrWhiteSpace(user.GenderPreference) ? "Anyone" : user.GenderPreference,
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
        HasSubmittedId = !string.IsNullOrWhiteSpace(user.IdCardImagePath),
        TrustRating = user.TrustRating,
        ReviewCount = user.ReviewCount,
        AvatarUrl = user.AvatarUrl,
        WalletBalance = user.WalletBalance,
        TermsAccepted = user.TermsAcceptedAt.HasValue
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
    public async Task<IActionResult> Login(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            var existing = await _userManager.GetUserAsync(User);
            if (existing != null)
                return RedirectToAction("Index", "Home");

            await _signInManager.SignOutAsync();
        }

        ViewData["ReturnUrl"] = returnUrl;
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginViewModel model, string? returnUrl = null)
    {
        ViewData["ReturnUrl"] = returnUrl;

        if (!ModelState.IsValid)
            return View(model);

        var cleanIdentifier = model.Email.Trim();
        var user = await FindUserByIdentifierAsync(cleanIdentifier);
        if (user == null)
        {
            ModelState.AddModelError(nameof(model.Email), "This email does not exist.");
            return View(model);
        }

        var loginUserName = user.UserName ?? cleanIdentifier;

        var result = await _signInManager.PasswordSignInAsync(
            loginUserName,
            model.Password,
            model.RememberMe,
            lockoutOnFailure: false);

        if (result.Succeeded)
        {
            var firstName = (user.FullName ?? "Commuter").Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "Commuter";
            TempData["ToastMessage"] = $"Welcome back, {firstName}!";

            if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
                return Redirect(returnUrl);

            return RedirectToAction("Index", "Home");
        }

        ModelState.AddModelError(string.Empty, "Invalid username or password.");
        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AutoLogin(string? returnUrl = null, string? accountEmail = null)
    {
        if (!IsDevAutoLoginAllowed())
            return NotFound();

        var email = string.IsNullOrWhiteSpace(accountEmail) ? "prince@wayfer.local" : accountEmail.Trim();
        var isAdminLogin = string.Equals(email, "admin@wayfer.local", StringComparison.OrdinalIgnoreCase);

        var user = await _userManager.FindByEmailAsync(email);

        if (user == null && isAdminLogin)
        {
            var roleManager = HttpContext.RequestServices.GetRequiredService<RoleManager<IdentityRole>>();
            if (!await roleManager.RoleExistsAsync("Admin"))
            {
                await roleManager.CreateAsync(new IdentityRole("Admin"));
            }

            user = new ApplicationUser
            {
                UserName = "admin@wayfer.local",
                Email = "admin@wayfer.local",
                EmailConfirmed = true,
                FullName = "Wayfer Admin",
                PhoneNumber = "09170000000",
                PhoneNumberConfirmed = true,
                SchoolOrCompany = "Wayfer Admin",
                CommuterType = "Admin",
                Gender = "Other",
                Age = 21,
                Classification = "Admin",
                IdNumber = "ADMIN-001",
                VerificationStatus = "Verified",
                TrustRating = 10.0,
                ReviewCount = 0,
                WalletBalance = 0m,
                Handle = "@wayferadmin",
                Bio = "",
                Mbti = "INTJ",
                Zodiac = "Aries",
                Location = "Manila"
            };

            var createResult = await _userManager.CreateAsync(user, "Wayfer123");
            if (!createResult.Succeeded)
            {
                var err = string.Join("; ", createResult.Errors.Select(e => e.Description));
                TempData["ToastMessage"] = $"Could not create admin account: {err}";
                return RedirectToAction(nameof(Login));
            }

            await _userManager.AddToRoleAsync(user, "Admin");
        }
        else if (user == null)
        {
            user = await _userManager.Users.FirstOrDefaultAsync();
        }

        if (user == null)
        {
            TempData["ToastMessage"] = $"Dev Mode: Account '{email}' not found in the active database.";
            return RedirectToAction(nameof(Login));
        }

        if (isAdminLogin && !await _userManager.IsInRoleAsync(user, "Admin"))
        {
            var roleManager = HttpContext.RequestServices.GetRequiredService<RoleManager<IdentityRole>>();
            if (!await roleManager.RoleExistsAsync("Admin"))
            {
                await roleManager.CreateAsync(new IdentityRole("Admin"));
            }
            await _userManager.AddToRoleAsync(user, "Admin");
        }

        await _signInManager.SignInAsync(user, isPersistent: false);
        TempData["ToastMessage"] = $"Dev Mode: Signed in as {user.FullName}";

        if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
            return Redirect(returnUrl);

        if (await _userManager.IsInRoleAsync(user, "Admin"))
            return RedirectToAction("Index", "Admin");

        return RedirectToAction("Index", "Home");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SendLoginOtp(string identifier, string? returnUrl = null)
    {
        ViewData["ReturnUrl"] = returnUrl;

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

        var targetEmail = string.IsNullOrWhiteSpace(user.Email) ? clean : user.Email;
        var challenge = _otp.CreateChallenge(targetEmail, LoginPurpose, user.Id);
        var sent = await _email.SendVerificationCodeAsync(targetEmail, challenge.Code);
        if (!sent) TempData["FallbackOtpCode"] = challenge.Code;
        TempData["StatusMessage"] = sent
            ? $"A 6-digit verification code has been sent to {targetEmail}."
            : $"Email service is in offline mode. Use code {challenge.Code} to verify {targetEmail}.";

        return RedirectToAction(nameof(VerifyOtp), new
        {
            purpose = LoginPurpose,
            challengeId = challenge.ChallengeId,
            returnUrl
        });
    }

    [HttpGet]
    public IActionResult ForgotPassword() => View();

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ForgotPassword(string email)
    {
        var clean = (email ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(clean))
        {
            ModelState.AddModelError(string.Empty, "Enter your registered email address.");
            return View();
        }

        var user = await FindUserByIdentifierAsync(clean);
        if (user == null || string.IsNullOrWhiteSpace(user.Email))
        {
            ModelState.AddModelError(string.Empty, "No Wayfer account found with that email.");
            return View();
        }

        var challenge = _otp.CreateChallenge(user.Email, "PasswordReset", user.Id);
        var verifyUrl = Url.Action(nameof(VerifyResetLink), "Account", new { challengeId = challenge.ChallengeId }, Request.Scheme) ?? "";
        var sent = await _email.SendPasswordResetLinkAsync(user.Email, verifyUrl);
        if (!sent) TempData["FallbackResetLink"] = verifyUrl;
        TempData["StatusMessage"] = sent
            ? $"We sent a verification link to {user.Email}. Click the link in your email to continue resetting your password."
            : $"Email service is in offline mode. Click the verification link below to continue resetting your password.";

        return RedirectToAction(nameof(ResetPassword), new { challengeId = challenge.ChallengeId, email = user.Email });
    }

    [HttpGet]
    public IActionResult VerifyResetLink(string challengeId)
    {
        if (!_otp.MarkLinkVerified(challengeId))
        {
            TempData["ErrorMessage"] = "This password reset link is invalid or expired.";
            return RedirectToAction(nameof(ForgotPassword));
        }
        var ch = _otp.GetChallenge(challengeId);
        TempData["StatusMessage"] = "Email verified! You can now set your new password.";
        return RedirectToAction(nameof(ResetPassword), new { challengeId, email = ch?.Target ?? "" });
    }

    [HttpGet]
    public IActionResult ResetPassword(string? challengeId = null, string? email = null)
    {
        var ch = _otp.GetChallenge(challengeId);
        ViewBag.ChallengeId = challengeId ?? "";
        ViewBag.Email = email ?? ch?.Target ?? "";
        ViewBag.LinkVerified = ch?.LinkVerified == true;
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResetPassword(string challengeId, string email, string newPassword, string confirmPassword)
    {
        var ch = _otp.GetChallenge(challengeId);
        ViewBag.ChallengeId = challengeId;
        ViewBag.Email = email;
        ViewBag.LinkVerified = ch?.LinkVerified == true;

        if (ch == null || !ch.LinkVerified || ch.Used || DateTime.UtcNow > ch.ExpiresAtUtc)
        {
            ModelState.AddModelError(string.Empty, "Please click the verification link sent to your email first.");
            return View();
        }

        if (string.IsNullOrWhiteSpace(newPassword) || newPassword.Length < 6)
        {
            ModelState.AddModelError(string.Empty, "Password must be at least 6 characters.");
            return View();
        }
        if (newPassword != confirmPassword)
        {
            ModelState.AddModelError(string.Empty, "Passwords do not match.");
            return View();
        }

        ch.Used = true;
        var user = ch.UserId != null
            ? await _userManager.FindByIdAsync(ch.UserId)
            : await FindUserByIdentifierAsync(email);

        if (user == null)
        {
            ModelState.AddModelError(string.Empty, "Account not found.");
            return View();
        }

        var resetToken = await _userManager.GeneratePasswordResetTokenAsync(user);
        var res = await _userManager.ResetPasswordAsync(user, resetToken, newPassword);
        if (!res.Succeeded)
        {
            foreach (var err in res.Errors) ModelState.AddModelError(string.Empty, err.Description);
            return View();
        }

        TempData["ToastMessage"] = "Password reset successful! You can now log in.";
        return RedirectToAction(nameof(Login));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        var user = await _userManager.GetUserAsync(User);
        if (user != null)
        {
            // Close any open, unbooked solo session hosted by this creator so signing out
            // never leaves an abandoned active session. Never terminate legitimate rides that
            // already have accepted participants or confirmed bookings/boarding, and never delete history.
            var openHostedSessions = await _db.RideSessions
                .Include(r => r.Participants)
                .Where(r => r.HostUserId == user.Id && r.Status == "Open")
                .ToListAsync();

            var closedIds = new List<int>();
            foreach (var session in openHostedSessions)
            {
                var hasAcceptedParticipants = session.Participants.Any(p => p.Status == "Accepted");
                var hasAnyBooking = session.HostBooked || session.Participants.Any(p => p.HasBooked);

                if (!hasAcceptedParticipants && !hasAnyBooking)
                {
                    session.Status = "Cancelled";
                    foreach (var pending in session.Participants.Where(p => p.Status == "Pending"))
                    {
                        pending.Status = "Rejected";
                    }
                    _db.ChatMessages.Add(new ChatMessage
                    {
                        RideSessionId = session.Id,
                        SenderUserId = user.Id,
                        IsSystem = true,
                        Content = $"{user.FullName} signed out. Unmatched ride session closed."
                    });
                    closedIds.Add(session.Id);
                }
            }

            if (closedIds.Count > 0)
            {
                await _db.SaveChangesAsync();
                await _hub.Clients.Group("discover-lobby").SendAsync("PartyListUpdated");
                foreach (var sid in closedIds)
                {
                    await _hub.Clients.Group($"ride-{sid}").SendAsync("PartyCancelled", new
                    {
                        rideSessionId = sid,
                        message = "The host signed out before matching completed."
                    });
                }
            }
        }

        await _signInManager.SignOutAsync();
        return RedirectToAction("Login", "Account");
    }

    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AcceptTerms(string? returnUrl = null)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return Unauthorized();

        if (!user.TermsAcceptedAt.HasValue)
        {
            user.TermsAcceptedAt = DateTime.UtcNow;
            await _userManager.UpdateAsync(user);
        }

        if (Request.Headers.XRequestedWith == "XMLHttpRequest" ||
            Request.Headers.Accept.Any(a => a != null && a.Contains("application/json", StringComparison.OrdinalIgnoreCase)))
        {
            return Json(new { ok = true, acceptedAt = user.TermsAcceptedAt });
        }

        TempData["ToastMessage"] = "Terms and Conditions accepted. Welcome to Wayfer!";
        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
            return Redirect(returnUrl);

        return RedirectToAction("Index", "Home");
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
        if (!model.AcceptTerms)
        {
            ModelState.AddModelError(nameof(model.AcceptTerms), "Please review and accept the Wayfer Terms and Conditions to continue.");
        }

        if (!ModelState.IsValid)
            return View(model);

        var cleanEmail = model.Email.Trim();
        var existingByEmail = await _userManager.FindByEmailAsync(cleanEmail);
        if (existingByEmail != null)
        {
            ModelState.AddModelError(nameof(model.Email), "This email has already been taken.");
            return View(model);
        }

        var cleanUsername = model.Username.Trim().TrimStart('@');
        var handleCandidate = "@" + cleanUsername.ToLowerInvariant();
        var existingByUsername = await _userManager.FindByNameAsync(cleanUsername)
                                 ?? await _userManager.Users.FirstOrDefaultAsync(u =>
                                     u.UserName != null && u.UserName.ToLower() == cleanUsername.ToLower() ||
                                     u.Handle.ToLower() == handleCandidate);
        if (existingByUsername != null)
        {
            ModelState.AddModelError(nameof(model.Username), "This username is already taken.");
            return View(model);
        }

        if (model.ValidIdFile == null || model.ValidIdFile.Length == 0)
        {
            ModelState.AddModelError(nameof(model.ValidIdFile), "Please upload a valid ID image for verification.");
            return View(model);
        }

        var idCardPath = await SaveValidIdFileAsync(model.ValidIdFile);
        if (idCardPath == null)
        {
            ModelState.AddModelError(nameof(model.ValidIdFile), "Please upload a JPG, PNG, WEBP, or PDF file (max 5 MB).");
            return View(model);
        }

        var user = new ApplicationUser
        {
            UserName = cleanUsername,
            Email = cleanEmail,
            FullName = model.FullName.Trim(),
            Gender = model.Gender,
            GenderPreference = "Anyone",
            SchoolOrCompany = string.IsNullOrWhiteSpace(model.InstitutionName) ? string.Empty : DbStringHelper.Truncate(model.InstitutionName.Trim(), 120),
            PhoneNumber = model.MobileNumber.Trim(),
            IdNumber = string.IsNullOrWhiteSpace(model.IdNumber) ? string.Empty : DbStringHelper.Truncate(model.IdNumber.Trim(), 50),
            IdCardImagePath = idCardPath,
            TermsAcceptedAt = DateTime.UtcNow,
            VerificationStatus = "Pending",
            TrustRating = 0.0,
            ReviewCount = 0,
            Mbti = string.Empty,
            Handle = handleCandidate,
            WalletBalance = 500m
        };

        var result = await _userManager.CreateAsync(user, model.Password);

        if (result.Succeeded)
        {
            // Do not sign in yet until email OTP is verified (prevents Back-button login bypass)
            var challenge = _otp.CreateChallenge(user.Email!, RegisterPurpose, user.Id);
            var sent = await _email.SendVerificationCodeAsync(user.Email!, challenge.Code);
            if (!sent) TempData["FallbackOtpCode"] = challenge.Code;
            TempData["StatusMessage"] = sent
                ? $"A 6-digit verification code has been sent to {user.Email}."
                : $"Email service is in offline mode. Use code {challenge.Code} to verify {user.Email}.";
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
        {
            if (challenge?.UserId != null)
            {
                var regUser = await _userManager.FindByIdAsync(challenge.UserId);
                if (regUser != null)
                {
                    regUser.EmailConfirmed = true;
                    await _userManager.UpdateAsync(regUser);
                    await _signInManager.SignInAsync(regUser, isPersistent: false);
                }
            }
            return RedirectToAction(nameof(FaceVerification));
        }

        if (!string.IsNullOrEmpty(model.ReturnUrl) && Url.IsLocalUrl(model.ReturnUrl))
            return Redirect(model.ReturnUrl);

        return RedirectToAction("Index", "Home");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResendOtp(string purpose = "Register", string? challengeId = null, string? returnUrl = null)
    {
        var old = _otp.GetChallenge(challengeId);
        var target = old?.Target ?? User.Identity?.Name ?? "";
        var fresh = _otp.CreateChallenge(target, old?.Purpose ?? purpose, old?.UserId);
        var sent = false;
        if (!string.IsNullOrWhiteSpace(target) && target.Contains('@'))
        {
            sent = await _email.SendVerificationCodeAsync(target, fresh.Code);
        }
        if (!sent) TempData["FallbackOtpCode"] = fresh.Code;

        TempData["StatusMessage"] = sent
            ? $"A new 6-digit verification code has been sent to {target}."
            : $"Email service is in offline mode. Use code {fresh.Code} to verify {target}.";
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
        return View();
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> FaceVerification(
        IFormFile? selfieFile,
        string? mode = null,
        string? faceVerified = null)
    {
        var isRealFaceVerified = string.Equals(faceVerified, "true", StringComparison.OrdinalIgnoreCase);

        if (!isRealFaceVerified)
        {
            TempData["ErrorMessage"] = "Liveness check incomplete. Please follow the head-turn and color-flash prompts inside the oval.";
            return RedirectToAction(nameof(FaceVerification), new { mode });
        }

        var user = await _userManager.GetUserAsync(User);
        if (user != null)
        {
            // Never auto-verify without an actual valid ID submission & admin review
            if (string.IsNullOrWhiteSpace(user.IdCardImagePath))
            {
                user.VerificationStatus = "Unverified";
                TempData["ToastMessage"] = "Face check complete! Please upload a valid ID to complete verification.";
            }
            else
            {
                if (user.VerificationStatus != "Verified")
                    user.VerificationStatus = "Pending";
                TempData["ToastMessage"] = user.VerificationStatus == "Verified"
                    ? "Face verification complete!"
                    : "Face check complete! Your valid ID is pending verification.";
            }
            await _userManager.UpdateAsync(user);
        }
        else
        {
            TempData["ToastMessage"] = "Face verification complete!";
        }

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

        if (model.BirthDate.HasValue)
        {
            var today = DateTime.Today;
            var dob = model.BirthDate.Value.Date;
            var computedAge = today.Year - dob.Year;
            if (dob > today.AddYears(-computedAge)) computedAge--;
            if (computedAge < 13 || computedAge > 120)
            {
                ModelState.AddModelError(nameof(model.BirthDate), "Age must be between 13 and 120 years old.");
                return View(model);
            }
            user.BirthDate = dob;
            user.Age = computedAge;
        }
        else
        {
            user.BirthDate = model.BirthDate;
            user.Age = model.Age;
        }
        user.Gender = model.Gender;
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

            var webRoot = string.IsNullOrWhiteSpace(_env.WebRootPath)
                ? Path.Combine(Directory.GetCurrentDirectory(), "wwwroot")
                : _env.WebRootPath;
            var uploadsFolder = Path.Combine(webRoot, "uploads");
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
    public async Task<IActionResult> UpdateProfile(
        string fullName,
        string handle,
        string? bio,
        string? schoolOrCompany,
        string? mbti = null,
        string? zodiac = null,
        string? genderPreference = null,
        IFormFile? avatarFile = null,
        bool removeAvatar = false)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return RedirectToAction(nameof(Login));

        if (!string.IsNullOrWhiteSpace(fullName))
            user.FullName = fullName.Trim();

        if (!string.IsNullOrWhiteSpace(handle))
            user.Handle = handle.Trim().StartsWith("@") ? handle.Trim() : "@" + handle.Trim();

        user.Bio = bio?.Trim() ?? "";

        user.SchoolOrCompany = string.IsNullOrWhiteSpace(schoolOrCompany)
            ? string.Empty
            : DbStringHelper.Truncate(schoolOrCompany.Trim(), 120);

        user.Mbti = string.IsNullOrWhiteSpace(mbti) ? string.Empty : mbti.Trim().ToUpperInvariant();

        if (!string.IsNullOrWhiteSpace(zodiac))
            user.Zodiac = zodiac.Trim();

        if (!string.IsNullOrWhiteSpace(genderPreference))
        {
            var allowedPrefs = new[] { "Anyone", "Same sex as you", "Same age as you" };
            user.GenderPreference = allowedPrefs.FirstOrDefault(a => string.Equals(a, genderPreference.Trim(), StringComparison.OrdinalIgnoreCase)) ?? "Anyone";
        }

        if (removeAvatar)
        {
            user.AvatarUrl = null;
        }
        else if (avatarFile != null && avatarFile.Length > 0)
        {
            var savedUrl = await SaveAvatarFileAsync(avatarFile);
            if (savedUrl == null)
            {
                TempData["ToastMessage"] = "Please upload a JPG, PNG, WEBP, or GIF image (max 5 MB).";
                return RedirectToAction(nameof(Profile));
            }
            user.AvatarUrl = savedUrl;
        }

        await _userManager.UpdateAsync(user);

        TempData["ToastMessage"] = "Profile updated";
        return RedirectToAction(nameof(Profile));
    }

    private async Task<string?> SaveAvatarFileAsync(IFormFile file)
    {
        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (!AllowedAvatarExtensions.Contains(extension) || file.Length > MaxAvatarBytes)
            return null;

        var webRoot = string.IsNullOrWhiteSpace(_env.WebRootPath)
            ? Path.Combine(Directory.GetCurrentDirectory(), "wwwroot")
            : _env.WebRootPath;
        var uploadsFolder = Path.Combine(webRoot, "uploads");
        Directory.CreateDirectory(uploadsFolder);

        var uniqueFileName = $"{Guid.NewGuid()}{extension}";
        var filePath = Path.Combine(uploadsFolder, uniqueFileName);

        await using var stream = new FileStream(filePath, FileMode.Create);
        await file.CopyToAsync(stream);
        return $"/uploads/{uniqueFileName}";
    }

    private async Task<string?> SaveValidIdFileAsync(IFormFile file)
    {
        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (!AllowedIdExtensions.Contains(extension) || file.Length > MaxAvatarBytes)
            return null;

        var webRoot = string.IsNullOrWhiteSpace(_env.WebRootPath)
            ? Path.Combine(Directory.GetCurrentDirectory(), "wwwroot")
            : _env.WebRootPath;
        var idsFolder = Path.Combine(webRoot, "uploads", "ids");
        Directory.CreateDirectory(idsFolder);

        var uniqueFileName = $"{Guid.NewGuid()}{extension}";
        var filePath = Path.Combine(idsFolder, uniqueFileName);

        await using var stream = new FileStream(filePath, FileMode.Create);
        await file.CopyToAsync(stream);
        return $"/uploads/ids/{uniqueFileName}";
    }

    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UploadValidId(IFormFile? validIdFile, string? idNumber = null)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return RedirectToAction(nameof(Login));

        if (validIdFile == null || validIdFile.Length == 0)
        {
            TempData["ToastMessage"] = "Please select a valid ID image or PDF to upload.";
            return RedirectToAction(nameof(Profile));
        }

        var savedUrl = await SaveValidIdFileAsync(validIdFile);
        if (savedUrl == null)
        {
            TempData["ToastMessage"] = "Please upload a JPG, PNG, WEBP, or PDF file (max 5 MB).";
            return RedirectToAction(nameof(Profile));
        }

        user.IdCardImagePath = savedUrl;
        if (!string.IsNullOrWhiteSpace(idNumber))
            user.IdNumber = idNumber.Trim();
        user.VerificationStatus = "Pending";
        await _userManager.UpdateAsync(user);

        TempData["ToastMessage"] = "Valid ID submitted! Status: Pending Verification.";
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

        var rawMoments = await _db.UserMoments
            .Where(m => m.UserId == target.Id)
            .OrderByDescending(m => m.CreatedAt)
            .ToListAsync();

        var momentIds = rawMoments.Select(m => m.Id).ToList();
        var commentsByMoment = await _db.MomentComments
            .Include(c => c.User)
            .Where(c => momentIds.Contains(c.UserMomentId))
            .OrderBy(c => c.CreatedAt)
            .ToListAsync();

        var moments = rawMoments.Select(m =>
        {
            var mComments = commentsByMoment
                .Where(c => c.UserMomentId == m.Id)
                .Select(c => new MomentCommentItem
                {
                    Id = c.Id,
                    AuthorId = c.UserId,
                    AuthorName = c.User?.FullName ?? "Wayfriend",
                    AuthorHandle = string.IsNullOrWhiteSpace(c.User?.Handle) ? "wayfer" : c.User!.Handle.TrimStart('@'),
                    AuthorAvatarUrl = AvatarHelper.CleanUrl(c.User?.AvatarUrl),
                    Content = c.Content,
                    TimeLabel = c.CreatedAt.ToLocalTime().ToString("MMM d • h:mm tt")
                })
                .ToList();

            return new MomentPost
            {
                Id = m.Id,
                AuthorHandle = string.IsNullOrWhiteSpace(target.Handle) ? "wayfer" : target.Handle.TrimStart('@'),
                Content = m.Content,
                Likes = m.Likes,
                Comments = mComments.Count,
                Shares = m.Shares,
                AccentEmoji = m.AccentEmoji,
                Mood = MapMomentMood(m.AccentEmoji),
                ImageUrl = m.ImageUrl,
                TimeLabel = m.CreatedAt.ToLocalTime().ToString("MMM d • h:mm tt"),
                CommentItems = mComments
            };
        }).ToList();

        var ridesCount = await _db.RideSessions.CountAsync(r =>
            r.HostUserId == target.Id || r.Participants.Any(p => p.PassengerUserId == target.Id && p.Status != "Rejected"));

        var initials = AvatarHelper.Initials(target.FullName);
        var profile = new WayfriendPublicProfile
        {
            Id = target.Id,
            IsOwnProfile = isOwn,
            FullName = target.FullName,
            Handle = string.IsNullOrWhiteSpace(target.Handle) ? "@wayfer" : target.Handle,
            Bio = target.Bio,
            Initials = initials,
            AvatarUrl = AvatarHelper.CleanUrl(target.AvatarUrl),
            VerificationStatus = target.VerificationStatus,
            RidesCount = ridesCount,
            AccountAge = $"Member since {target.CreatedAt:MMM yyyy}",
            Zodiac = target.Zodiac,
            Mbti = target.Mbti,
            SchoolOrCompany = target.SchoolOrCompany ?? string.Empty,
            Location = target.Location,
            Interests = new List<string> { "Carpooling", "Commuting" },
            OverallRating = target.ReviewCount > 0 ? target.TrustRating : 0.0,
            ReviewCount = target.ReviewCount,
            Punctuality = target.ReviewCount > 0 ? Math.Round(target.TrustRating, 1) : 0.0,
            Attitude = target.ReviewCount > 0 ? Math.Round(target.TrustRating, 1) : 0.0,
            Responsiveness = target.ReviewCount > 0 ? Math.Round(target.TrustRating, 1) : 0.0,
            Moments = moments
        };

        return View(profile);
    }

    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddMoment(string? content, string accentEmoji = "vibes", IFormFile? momentImage = null)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return RedirectToAction(nameof(Login));

        var clean = (content ?? string.Empty).Trim();
        var mood = MapMomentMood(accentEmoji);
        string? imageUrl = null;

        if (momentImage != null && momentImage.Length > 0 && momentImage.Length <= MaxAvatarBytes)
        {
            var ext = Path.GetExtension(momentImage.FileName).ToLowerInvariant();
            if (AllowedAvatarExtensions.Contains(ext))
            {
                var webRoot = string.IsNullOrWhiteSpace(_env.WebRootPath)
                    ? Path.Combine(Directory.GetCurrentDirectory(), "wwwroot")
                    : _env.WebRootPath;
                var momentsFolder = Path.Combine(webRoot, "uploads", "moments");
                Directory.CreateDirectory(momentsFolder);
                var fileName = $"{Guid.NewGuid()}{ext}";
                var filePath = Path.Combine(momentsFolder, fileName);
                await using var stream = new FileStream(filePath, FileMode.Create);
                await momentImage.CopyToAsync(stream);
                imageUrl = $"/uploads/moments/{fileName}";
            }
        }

        if (!string.IsNullOrWhiteSpace(clean) || imageUrl != null)
        {
            _db.UserMoments.Add(new UserMoment
            {
                UserId = user.Id,
                Content = clean.Length > 400 ? clean[..400] : clean,
                AccentEmoji = mood,
                ImageUrl = imageUrl
            });
            await _db.SaveChangesAsync();
            TempData["ToastMessage"] = "Moment posted to your feed!";
        }

        return RedirectToAction(nameof(Wayfriend), new { id = "me" });
    }

    private static string MapMomentMood(string? raw) => (raw ?? "").Trim().ToLowerInvariant() switch
    {
        "commute" or "🚗" => "commute",
        "coffee" or "☕" => "coffee",
        "music" or "🎧" => "music",
        "campus" or "🎓" => "campus",
        _ => "vibes"
    };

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
            if (target.ReviewCount <= 0 || target.TrustRating <= 0)
            {
                target.TrustRating = avg;
                target.ReviewCount = 1;
            }
            else
            {
                target.TrustRating = Math.Round(((target.TrustRating * target.ReviewCount) + avg) / (target.ReviewCount + 1), 1);
                target.ReviewCount += 1;
            }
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

    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddMomentComment(string wayfriendId, int momentId, string? content)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return RedirectToAction(nameof(Login));

        var clean = (content ?? string.Empty).Trim();
        if (!string.IsNullOrWhiteSpace(clean))
        {
            var exists = await _db.UserMoments.AnyAsync(m => m.Id == momentId);
            if (exists)
            {
                _db.MomentComments.Add(new MomentComment
                {
                    UserMomentId = momentId,
                    UserId = user.Id,
                    Content = clean.Length > 400 ? clean[..400] : clean
                });
                await _db.SaveChangesAsync();
                TempData["ToastMessage"] = "Comment posted!";
            }
        }
        return RedirectToAction(nameof(Wayfriend), new { id = wayfriendId });
    }

    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ShareMoment(string wayfriendId, int momentId)
    {
        var user = await _userManager.GetUserAsync(User);
        if (user == null) return RedirectToAction(nameof(Login));

        var dbMoment = await _db.UserMoments
            .Include(m => m.User)
            .FirstOrDefaultAsync(m => m.Id == momentId);
        if (dbMoment != null)
        {
            dbMoment.Shares += 1;
            var authorName = dbMoment.User?.FullName ?? "Wayfriend";
            var sharedBody = string.IsNullOrWhiteSpace(dbMoment.Content)
                ? $"Shared a moment from {authorName}"
                : $"Shared from {authorName}: {dbMoment.Content}";
            _db.UserMoments.Add(new UserMoment
            {
                UserId = user.Id,
                Content = sharedBody.Length > 400 ? sharedBody[..400] : sharedBody,
                AccentEmoji = dbMoment.AccentEmoji,
                ImageUrl = dbMoment.ImageUrl
            });
            await _db.SaveChangesAsync();
            TempData["ToastMessage"] = "Shared to your Moments feed!";
        }
        return RedirectToAction(nameof(Wayfriend), new { id = wayfriendId });
    }
}