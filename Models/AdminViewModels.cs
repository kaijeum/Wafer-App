using Wafer.Models;

namespace Wafer.Models
{
    public class AdminHomeViewModel
    {
        public int AccountsCount { get; set; }
        public int OpenAppealsCount { get; set; }
        public int PendingValidationCount { get; set; }
        public List<AdminReviewCardViewModel> FlaggedReviews { get; set; } = new();
    }

    public class AdminReviewCardViewModel
    {
        public int ReviewId { get; set; }
        public string ReviewerName { get; set; } = "Unknown User";
        public string? AvatarUrl { get; set; }
        public string Content { get; set; } = "";
        public int Rating { get; set; }
        public DateTime CreatedAt { get; set; }
    }

    public class AdminUserRowViewModel
    {
        public string UserId { get; set; } = "";
        public string FullName { get; set; } = "Unnamed User";
        public string? DateOfBirth { get; set; }
        public string? MobileNumber { get; set; }
        public string? Email { get; set; }
        public string? Gender { get; set; }
        public string? Classification { get; set; }
        public string? IdNumber { get; set; }
        public string VerificationStatus { get; set; } = "Pending";
        public double AverageRating { get; set; }
        public bool IsLockedOut { get; set; }
        public DateTimeOffset? LockoutEnd { get; set; }
    }

    public class AdminValidationDetailViewModel
    {
        public string UserId { get; set; } = "";
        public string FullName { get; set; } = "Unnamed User";
        public string? Email { get; set; }
        public string? MobileNumber { get; set; }
        public string? Gender { get; set; }
        public string? Classification { get; set; }
        public string? IdNumber { get; set; }
        public string VerificationStatus { get; set; } = "Pending";
        public string? IdImageUrl { get; set; }
        public string? FaceImageUrl { get; set; }
    }

    public class AdminAppealRowViewModel
    {
        public int ReportId { get; set; }
        public int SessionId { get; set; }
        public string ReportedUserId { get; set; } = "";
        public string ReportedUserName { get; set; } = "Unknown User";
        public string? ReportedAvatarUrl { get; set; }
        public string ReporterUserName { get; set; } = "Unknown Reporter";
        public string Reason { get; set; } = "";
        public string AppealText { get; set; } = "";
        public string ResolutionStatus { get; set; } = "Open";
        public double? LastKnownLat { get; set; }
        public double? LastKnownLng { get; set; }
        public DateTime CreatedAt { get; set; }
    }

    public class AdminAccountsViewModel
    {
        public string ActiveFilter { get; set; } = "All";
        public string? SearchQuery { get; set; }
        public List<AdminUserRowViewModel> Users { get; set; } = new();
    }

    public class AdminActivityViewModel
    {
        public AdminUserRowViewModel User { get; set; } = new();
        public int HostedRidesCount { get; set; }
        public int JoinedRidesCount { get; set; }
        public int MessagesSentCount { get; set; }
        public List<AdminAppealRowViewModel> ReportsAgainstUser { get; set; } = new();
        public List<AdminAppealRowViewModel> ReportsFiledByUser { get; set; } = new();
    }
}