using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Http;

namespace Wafer.Models.ViewModels;

public class RegisterViewModel
{
    [Required(ErrorMessage = "Full name is required.")]
    [Display(Name = "Full Name")]
    public string FullName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Username is required.")]
    [StringLength(30, MinimumLength = 3, ErrorMessage = "Username must be between 3 and 30 characters.")]
    [RegularExpression(@"^[a-zA-Z0-9._-]+$", ErrorMessage = "Username may only contain letters, numbers, dots, underscores, or hyphens.")]
    [Display(Name = "Username")]
    public string Username { get; set; } = string.Empty;

    [Required(ErrorMessage = "Email address is required.")]
    [EmailAddress(ErrorMessage = "Enter a valid email address.")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Gender is required.")]
    public string Gender { get; set; } = string.Empty;

    [StringLength(120)]
    [Display(Name = "School / Company (Optional)")]
    public string? InstitutionName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Mobile number is required.")]
    [Phone(ErrorMessage = "Enter a valid mobile number.")]
    public string MobileNumber { get; set; } = string.Empty;

    [StringLength(50)]
    [Display(Name = "Student / Employee ID Number (Optional)")]
    public string? IdNumber { get; set; } = string.Empty;

    [Required(ErrorMessage = "Please upload a valid ID image for verification.")]
    [Display(Name = "Valid ID Photo")]
    public IFormFile? ValidIdFile { get; set; }

    [Required(ErrorMessage = "Password is required.")]
    [StringLength(100, ErrorMessage = "Password must be at least {2} characters.", MinimumLength = 6)]
    [DataType(DataType.Password)]
    public string Password { get; set; } = string.Empty;

    [Required(ErrorMessage = "Please confirm your password.")]
    [DataType(DataType.Password)]
    [Display(Name = "Confirm Password")]
    [Compare("Password", ErrorMessage = "Passwords do not match.")]
    public string ConfirmPassword { get; set; } = string.Empty;

    [Display(Name = "Agree to Terms and Conditions")]
    public bool AcceptTerms { get; set; } = false;
}