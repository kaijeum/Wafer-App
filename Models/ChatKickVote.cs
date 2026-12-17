using System.ComponentModel.DataAnnotations;

namespace Wafer.Models;

public class ChatKickVote
{
    public int Id { get; set; }

    public int RideSessionId { get; set; }
    public RideSession? RideSession { get; set; }

    [Required]
    public string TargetUserId { get; set; } = string.Empty;

    [Required]
    public string VoterUserId { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
