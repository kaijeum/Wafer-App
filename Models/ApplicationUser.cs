using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.AspNetCore.Identity;

namespace Wafer.Models;

public class ApplicationUser : IdentityUser
{
    [Required, StringLength(100)]
    public string FullName { get; set; } = string.Empty;

    [StringLength(120)]
    public string? SchoolOrCompany { get; set; } = string.Empty;

    [Required, StringLength(30)]
    public string CommuterType { get; set; } = "Student";

    public string? IdCardImagePath { get; set; }

    public DateTime? BirthDate { get; set; }

    [StringLength(30)]
    public string Gender { get; set; } = string.Empty;

    [StringLength(40)]
    public string GenderPreference { get; set; } = "Anyone";

    public int? Age { get; set; }

    [StringLength(50)]
    public string Classification { get; set; } = string.Empty;

    [StringLength(50)]
    public string? IdNumber { get; set; } = string.Empty;

    public DateTime? TermsAcceptedAt { get; set; }
    public DateTime? LastSeenUtc { get; set; }

    public string? AvatarUrl { get; set; }

    [StringLength(100)]
    public string? EmergencyContactName { get; set; }

    [StringLength(100)]
    public string? EmergencyContactNumber { get; set; }

    [Required, StringLength(30)]
    public string VerificationStatus { get; set; } = "Pending";

    public double TrustRating { get; set; } = 0.0;

    public int ReviewCount { get; set; } = 0;

    [Column(TypeName = "decimal(10,2)")]
    public decimal WalletBalance { get; set; } = 1250m;

    public bool AutoPaySplits { get; set; } = true;

    [StringLength(50)]
    public string Handle { get; set; } = string.Empty;

    [StringLength(160)]
    public string Bio { get; set; } = "Daily Wayfer commuter";

    [StringLength(10)]
    public string Mbti { get; set; } = string.Empty;

    [StringLength(20)]
    public string Zodiac { get; set; } = "Gemini";

    [StringLength(160)]
    public string Location { get; set; } = "Anonas St, Sta. Mesa, Manila";

    public double PickupLat { get; set; } = 14.5995;
    public double PickupLng { get; set; } = 121.0114;

    [StringLength(160)]
    public string Destination { get; set; } = "Sampaloc, Manila";

    public double DestLat { get; set; } = 14.6095;
    public double DestLng { get; set; } = 120.9917;

    public double SearchRadiusKm { get; set; } = 1.8;

    [StringLength(160)]
    public string HomeAddress { get; set; } = string.Empty;

    [StringLength(160)]
    public string WorkAddress { get; set; } = string.Empty;

    [StringLength(160)]
    public string SavedPlaceAddress { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}