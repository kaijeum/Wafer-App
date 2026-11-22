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

    [Required, StringLength(20)]
    public string VerificationStatus { get; set; } = "Pending";

    public double TrustRating { get; set; } = 5.0;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}