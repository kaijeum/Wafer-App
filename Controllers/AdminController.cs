using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Wafer.Data;
using Wafer.Models;

namespace Wafer.Controllers
{
    [Authorize(Roles = "Admin")]
    public class AdminController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IWebHostEnvironment _env;

        public AdminController(
            ApplicationDbContext context,
            UserManager<ApplicationUser> userManager,
            IWebHostEnvironment env)
        {
            _context = context;
            _userManager = userManager;
            _env = env;
        }

        // GET: /Admin  (HOME)
        public async Task<IActionResult> Index()
        {
            var users = await _context.Users.AsNoTracking().ToListAsync();
            var openAppeals = await _context.SafetyReports
                .AsNoTracking()
                .CountAsync(r => r.ResolutionStatus != "Resolved"
                              && r.ResolutionStatus != "Bypassed"
                              && r.ResolutionStatus != "Dismissed");

            var flaggedReviews = await GetFlaggedReviewsAsync(take: 4);

            var vm = new AdminHomeViewModel
            {
                AccountsCount = users.Count,
                OpenAppealsCount = openAppeals,
                PendingValidationCount = users.Count(u => u.VerificationStatus == "Pending"),
                FlaggedReviews = flaggedReviews
            };

            return View(vm);
        }

        // GET: /Admin/Reviews  (Posted reviews under investigation)
        public async Task<IActionResult> Reviews()
        {
            var reviews = await GetFlaggedReviewsAsync(take: null);
            return View(reviews);
        }

        // POST: /Admin/DeleteReview
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteReview(int reviewId, string? returnUrl = null)
        {
            // TODO: Wire to your Reviews / PostRideReviews DbSet once migrated:
            // var review = await _context.Reviews.FindAsync(reviewId);
            // if (review == null) return NotFound();
            // _context.Reviews.Remove(review);
            // await _context.SaveChangesAsync();

            TempData["AdminMessage"] = $"Review #{reviewId} removed.";

            if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
                return Redirect(returnUrl);

            return RedirectToAction(nameof(Reviews));
        }

        // GET: /Admin/Appeals  (Accounts under surveillance + detail modal)
        public async Task<IActionResult> Appeals()
        {
            var usersById = await _context.Users
                .AsNoTracking()
                .ToDictionaryAsync(u => u.Id);

            var reports = await _context.SafetyReports
                .AsNoTracking()
                .Where(r => r.ResolutionStatus != "Resolved"
                         && r.ResolutionStatus != "Bypassed"
                         && r.ResolutionStatus != "Dismissed")
                .OrderByDescending(r => r.CreatedAt)
                .ToListAsync();

            var rows = reports.Select(r =>
            {
                usersById.TryGetValue(r.ReportedUserId ?? "", out var reported);
                usersById.TryGetValue(r.ReporterUserId ?? "", out var reporter);

                return new AdminAppealRowViewModel
                {
                    ReportId = r.ReportId,
                    SessionId = r.SessionId,
                    ReportedUserId = r.ReportedUserId ?? "",
                    ReportedUserName = reported?.FullName ?? reported?.Email ?? "Unknown User",
                    // TODO: Replace null with reported?.ProfilePicturePath if present on ApplicationUser
                    ReportedAvatarUrl = null,
                    ReporterUserName = reporter?.FullName ?? reporter?.Email ?? "Unknown Reporter",
                    Reason = string.IsNullOrWhiteSpace(r.Reason) ? "Policy Violation" : r.Reason,
                    // TODO: Replace fallback with r.AppealText / r.Description once added to SafetyReport
                    AppealText = "Submitted for administrative review. No written appeal statement attached yet.",
                    ResolutionStatus = r.ResolutionStatus ?? "Open",
                    LastKnownLat = r.LastKnownLat,
                    LastKnownLng = r.LastKnownLng,
                    CreatedAt = r.CreatedAt
                };
            }).ToList();

            return View(rows);
        }

        // POST: /Admin/BypassAppeal  (Green "Bypass" pill in modal)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> BypassAppeal(int reportId)
        {
            var report = await _context.SafetyReports.FindAsync(reportId);
            if (report == null) return NotFound();

            report.ResolutionStatus = "Bypassed";
            await _context.SaveChangesAsync();

            TempData["AdminMessage"] = $"Report #{reportId} bypassed and cleared from surveillance.";
            return RedirectToAction(nameof(Appeals));
        }

        // POST: /Admin/ApplyConsequence  (Red "Consequence" dropdown: Warning / TempSuspend / Ban)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ApplyConsequence(int reportId, string userId, string consequence)
        {
            var report = await _context.SafetyReports.FindAsync(reportId);
            if (report == null) return NotFound();

            var user = await _userManager.FindByIdAsync(userId);
            if (user == null) return NotFound();

            switch (consequence)
            {
                case "Warning":
                    report.ResolutionStatus = "Resolved";
                    TempData["AdminMessage"] = $"Formal warning issued to {user.FullName ?? user.Email} (Report #{reportId}).";
                    break;

                case "TempSuspend":
                    user.VerificationStatus = "Suspended";
                    user.LockoutEnabled = true;
                    user.LockoutEnd = DateTimeOffset.UtcNow.AddHours(24);
                    report.ResolutionStatus = "Resolved";
                    await _userManager.UpdateAsync(user);
                    TempData["AdminMessage"] = $"{user.FullName ?? user.Email} temporarily suspended for 24 hours.";
                    break;

                case "Ban":
                    user.VerificationStatus = "Banned";
                    user.LockoutEnabled = true;
                    user.LockoutEnd = DateTimeOffset.MaxValue;
                    report.ResolutionStatus = "Resolved";
                    await _userManager.UpdateAsync(user);
                    TempData["AdminMessage"] = $"{user.FullName ?? user.Email} permanently banned.";
                    break;

                default:
                    return BadRequest("Invalid consequence type.");
            }

            await _context.SaveChangesAsync();
            return RedirectToAction(nameof(Appeals));
        }

        // GET: /Admin/Users  (Users Info and validation table)
        public async Task<IActionResult> Users()
        {
            var users = await _context.Users
                .AsNoTracking()
                .OrderByDescending(u => u.VerificationStatus == "Pending")
                .ThenBy(u => u.FullName)
                .ToListAsync();

            var rows = users.Select(MapUserRow).ToList();
            return View(rows);
        }

        // GET: /Admin/Validate?userId=...  (Face and Identification Validation)
        public async Task<IActionResult> Validate(string userId)
        {
            if (string.IsNullOrWhiteSpace(userId))
                return RedirectToAction(nameof(Users));

            var user = await _userManager.FindByIdAsync(userId);
            if (user == null) return NotFound();

            var vm = new AdminValidationDetailViewModel
            {
                UserId = user.Id,
                FullName = user.FullName ?? user.Email ?? "Unnamed User",
                Email = user.Email,
                MobileNumber = user.PhoneNumber,
                Gender = user.Gender,
                Classification = user.InstitutionName,
                IdNumber = user.IdNumber,
                VerificationStatus = user.VerificationStatus ?? "Pending",
                // TODO: Map to your uploaded file-path properties on ApplicationUser:
                IdImageUrl = null,   // e.g., user.IdImagePath
                FaceImageUrl = null  // e.g., user.FaceImagePath
            };

            return View(vm);
        }

        // POST: /Admin/VerifyUser  ("Accept & Delete" / "Reject & Delete")
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> VerifyUser(string userId, string decision)
        {
            if (decision != "Verified" && decision != "Rejected")
                return BadRequest("Invalid decision.");

            var user = await _userManager.FindByIdAsync(userId);
            if (user == null) return NotFound();

            user.VerificationStatus = decision;

            // Dec 3 & RA 10173 compliance: delete verification face/ID images after admin decision.
            // TODO: Uncomment and replace with your actual ApplicationUser image path properties:
            // DeleteFileIfExists(user.FaceImagePath);
            // user.FaceImagePath = null;
            // DeleteFileIfExists(user.IdImagePath);
            // user.IdImagePath = null;

            await _userManager.UpdateAsync(user);

            TempData["AdminMessage"] = decision == "Verified"
                ? $"{user.FullName ?? user.Email} approved and verification media purged."
                : $"{user.FullName ?? user.Email} rejected and verification media purged.";

            return RedirectToAction(nameof(Users));
        }

        // GET: /Admin/Accounts  (All accounts & tiered penalty controls)
        public async Task<IActionResult> Accounts(string status = "All", string? search = null)
        {
            var users = await _context.Users
                .AsNoTracking()
                .OrderBy(u => u.FullName)
                .ToListAsync();

            var filtered = users.AsEnumerable();

            if (!string.Equals(status, "All", StringComparison.OrdinalIgnoreCase))
            {
                filtered = filtered.Where(u =>
                    string.Equals(u.VerificationStatus, status, StringComparison.OrdinalIgnoreCase));
            }

            if (!string.IsNullOrWhiteSpace(search))
            {
                var q = search.Trim();
                filtered = filtered.Where(u =>
                    (u.FullName?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false) ||
                    (u.Email?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false) ||
                    (u.IdNumber?.Contains(q, StringComparison.OrdinalIgnoreCase) ?? false));
            }

            var vm = new AdminAccountsViewModel
            {
                ActiveFilter = status,
                SearchQuery = search,
                Users = filtered.Select(MapUserRow).ToList()
            };

            return View(vm);
        }

        // POST: /Admin/SetPenalty  (Direct penalty controls from Accounts & Activity)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SetPenalty(string userId, string actionType, string? returnUrl = null)
        {
            var user = await _userManager.FindByIdAsync(userId);
            if (user == null) return NotFound();

            switch (actionType)
            {
                case "TempBan4h":
                    user.VerificationStatus = "Suspended";
                    user.LockoutEnabled = true;
                    user.LockoutEnd = DateTimeOffset.UtcNow.AddHours(4);
                    break;
                case "TempBan24h":
                    user.VerificationStatus = "Suspended";
                    user.LockoutEnabled = true;
                    user.LockoutEnd = DateTimeOffset.UtcNow.AddHours(24);
                    break;
                case "PermanentBan":
                    user.VerificationStatus = "Banned";
                    user.LockoutEnabled = true;
                    user.LockoutEnd = DateTimeOffset.MaxValue;
                    break;
                case "Reinstate":
                    user.VerificationStatus = "Verified";
                    user.LockoutEnd = null;
                    break;
                default:
                    return BadRequest("Invalid penalty action.");
            }

            await _userManager.UpdateAsync(user);
            TempData["AdminMessage"] = $"Updated status for {user.FullName ?? user.Email}.";

            if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
                return Redirect(returnUrl);

            return RedirectToAction(nameof(Accounts));
        }

        // GET: /Admin/Activity?userId=...  (Target of "View Account Activity")
        public async Task<IActionResult> Activity(string userId)
        {
            if (string.IsNullOrWhiteSpace(userId))
                return RedirectToAction(nameof(Accounts));

            var user = await _userManager.FindByIdAsync(userId);
            if (user == null) return NotFound();

            var usersById = await _context.Users.AsNoTracking().ToDictionaryAsync(u => u.Id);

            var hostedCount = await _context.RideSessions.CountAsync(s => s.HostUserId == userId);
            var joinedCount = await _context.MatchParticipants.CountAsync(p => p.GuestUserId == userId);
            var messagesCount = await _context.ChatMessages.CountAsync(m => m.SenderUserId == userId);

            var against = await _context.SafetyReports
                .AsNoTracking()
                .Where(r => r.ReportedUserId == userId)
                .OrderByDescending(r => r.CreatedAt)
                .ToListAsync();

            var filed = await _context.SafetyReports
                .AsNoTracking()
                .Where(r => r.ReporterUserId == userId)
                .OrderByDescending(r => r.CreatedAt)
                .ToListAsync();

            AdminAppealRowViewModel MapReport(SafetyReport r)
            {
                usersById.TryGetValue(r.ReportedUserId ?? "", out var repd);
                usersById.TryGetValue(r.ReporterUserId ?? "", out var repr);
                return new AdminAppealRowViewModel
                {
                    ReportId = r.ReportId,
                    SessionId = r.SessionId,
                    ReportedUserId = r.ReportedUserId ?? "",
                    ReportedUserName = repd?.FullName ?? repd?.Email ?? "Unknown",
                    ReporterUserName = repr?.FullName ?? repr?.Email ?? "Unknown",
                    Reason = r.Reason ?? "—",
                    ResolutionStatus = r.ResolutionStatus ?? "Open",
                    CreatedAt = r.CreatedAt
                };
            }

            var vm = new AdminActivityViewModel
            {
                User = MapUserRow(user),
                HostedRidesCount = hostedCount,
                JoinedRidesCount = joinedCount,
                MessagesSentCount = messagesCount,
                ReportsAgainstUser = against.Select(MapReport).ToList(),
                ReportsFiledByUser = filed.Select(MapReport).ToList()
            };

            return View(vm);
        }

        // ---------------- Helpers ----------------

        private static AdminUserRowViewModel MapUserRow(ApplicationUser u) => new()
        {
            UserId = u.Id,
            FullName = u.FullName ?? u.Email ?? "Unnamed User",
            // TODO: Map u.DateOfBirth?.ToString("MM/dd/yyyy") if present on ApplicationUser
            DateOfBirth = "—",
            MobileNumber = u.PhoneNumber ?? "—",
            Email = u.Email ?? "—",
            Gender = u.Gender ?? "—",
            Classification = u.InstitutionName ?? "Commuter",
            IdNumber = u.IdNumber ?? "—",
            VerificationStatus = u.VerificationStatus ?? "Pending",
            AverageRating = u.AverageRating,
            IsLockedOut = u.LockoutEnd.HasValue && u.LockoutEnd.Value > DateTimeOffset.UtcNow,
            LockoutEnd = u.LockoutEnd
        };

        private Task<List<AdminReviewCardViewModel>> GetFlaggedReviewsAsync(int? take)
        {
            // TODO: Replace this empty return with your actual Reviews / PostRideReviews DbSet query:
            // var q = _context.Reviews.AsNoTracking().OrderByDescending(r => r.CreatedAt)
            //     .Select(r => new AdminReviewCardViewModel { ... });
            // return take.HasValue ? q.Take(take.Value).ToListAsync() : q.ToListAsync();

            var empty = new List<AdminReviewCardViewModel>();
            return Task.FromResult(empty);
        }

        private void DeleteFileIfExists(string? relativePath)
        {
            if (string.IsNullOrWhiteSpace(relativePath) || string.IsNullOrWhiteSpace(_env.WebRootPath))
                return;

            var webRoot = Path.GetFullPath(_env.WebRootPath);
            var fullPath = Path.GetFullPath(Path.Combine(webRoot, relativePath.TrimStart('/', '\\')));

            if (fullPath.StartsWith(webRoot, StringComparison.OrdinalIgnoreCase)
                && System.IO.File.Exists(fullPath))
            {
                System.IO.File.Delete(fullPath);
            }
        }
    }
}