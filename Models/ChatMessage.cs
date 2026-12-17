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

    [StringLength(300)]
    public string? AttachmentUrl { get; set; }

    [StringLength(20)]
    public string? AttachmentType { get; set; }

    [StringLength(150)]
    public string? AttachmentName { get; set; }

    public bool IsSystem { get; set; } = false;
    public bool IsUnsent { get; set; } = false;

    public int? ReplyToMessageId { get; set; }

    [StringLength(100)]
    public string? ReplyToSenderName { get; set; }

    [StringLength(200)]
    public string? ReplyToPreview { get; set; }

    [StringLength(2000)]
    public string? ReactionsJson { get; set; }

    public DateTime SentAt { get; set; } = DateTime.UtcNow;
}
