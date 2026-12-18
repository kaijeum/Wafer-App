using System.ComponentModel.DataAnnotations;

namespace Wafer.Models;

public class MomentComment
{
    public int Id { get; set; }

    public int UserMomentId { get; set; }
    public UserMoment? UserMoment { get; set; }

    [Required]
    public string UserId { get; set; } = string.Empty;
    public ApplicationUser? User { get; set; }

    [Required, StringLength(400)]
    public string Content { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
