using System.ComponentModel.DataAnnotations;

namespace Wafer.Models;

public class ThreadReadReceipt
{
    public int Id { get; set; }

    [Required, StringLength(120)]
    public string ThreadKey { get; set; } = string.Empty;

    [Required]
    public string UserId { get; set; } = string.Empty;
    public ApplicationUser? User { get; set; }

    public int LastReadMessageId { get; set; }

    public DateTime ReadAt { get; set; } = DateTime.UtcNow;
}
