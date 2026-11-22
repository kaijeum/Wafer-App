using System.ComponentModel.DataAnnotations;

namespace Wafer.Models;

public class ChatMessage
{
    public int Id { get; set; }

    public int RideSessionId { get; set; }
    public RideSession? RideSession { get; set; }

    [Required]
    public string SenderUserId { get; set; } = string.Empty;
    public ApplicationUser? SenderUser { get; set; }

    [Required, StringLength(1000)]
    public string Content { get; set; } = string.Empty;

    public DateTime SentAt { get; set; } = DateTime.UtcNow;
}