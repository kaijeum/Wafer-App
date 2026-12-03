using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Identity;

namespace Wafer.Models;

public class ApplicationUser : IdentityUser
{
    [Required, StringLength(100)]
    public string FullName { get; set; } = string.Empty;

    [Required, StringLength(120)]
    public string SchoolOrCompany { get; set; } = string.Empty;

    [Required, StringLength(30)]
    public string CommuterType { get; set; } = "Student";

    public string? IdCardImagePath { get; set; }

    public DateTime? BirthDate { get; set; }

    [StringLength(30)]
    public string Gender { get; set; } = string.Empty;

    public int? Age { get; set; }

    [StringLength(50)]
    public string Classification { get; set; } = string.Empty;

    [StringLength(50)]
    public string IdNumber { get; set; } = string.Empty;

    public string? AvatarUrl { get; set; }

    [StringLength(100)]
    public string? EmergencyContactName { get; set; }

    [StringLength(100)]
    public string? EmergencyContactNumber { get; set; }

    [Required, StringLength(20)]
    public string VerificationStatus { get; set; } = "Pending";

    public double TrustRating { get; set; } = 5.0;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}