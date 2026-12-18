using System.ComponentModel.DataAnnotations;

namespace Wafer.Models;

public class UserMoment
{
    public int Id { get; set; }

    [Required]
    public string UserId { get; set; } = string.Empty;
    public ApplicationUser? User { get; set; }

    [Required, StringLength(400)]
    public string Content { get; set; } = string.Empty;

    [StringLength(12)]
    public string AccentEmoji { get; set; } = "✨";

    [StringLength(300)]
    public string? ImageUrl { get; set; }

    public int Likes { get; set; } = 0;

    public int Shares { get; set; } = 0;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
