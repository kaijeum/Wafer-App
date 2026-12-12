using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;

namespace Wafer.Models.ViewModels
{
    public class ProfileSetupViewModel
    {
        [Required]
        [DataType(DataType.Date)]
        public DateTime? BirthDate { get; set; }

        [Required]
        public string Gender { get; set; } = string.Empty;

        [Required]
        [Range(13, 120)]
        public int? Age { get; set; }

        [Required]
        public string Classification { get; set; } = string.Empty;
    }

    public class ProfilePictureViewModel
    {
        public IFormFile? AvatarFile { get; set; }

        [Required]
        public string FirstName { get; set; } = string.Empty;

        [Required]
        public string LastName { get; set; } = string.Empty;
    }
    public class VerifyOtpViewModel
    {
        public string Purpose { get; set; } = "Login"; // "Login" or "Register"

        public string? ReturnUrl { get; set; }

        public string? ChallengeId { get; set; }

        public string? Target { get; set; }

        [Required(ErrorMessage = "Please enter the 6-digit verification code.")]
        [RegularExpression(@"^\d{6}$", ErrorMessage = "Verification code must be 6 digits.")]
        public string OtpCode { get; set; } = string.Empty;
    }
}