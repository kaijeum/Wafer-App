using System.ComponentModel.DataAnnotations;

namespace Wafer.Models;

public class SafetyReport
{
    public int Id { get; set; }

    public int RideSessionId { get; set; }
    public RideSession? RideSession { get; set; }

    [Required]
    public string ReporterUserId { get; set; } = string.Empty;
    public ApplicationUser? ReporterUser { get; set; }

    [Required]
    public string ReportedUserId { get; set; } = string.Empty;
    public ApplicationUser? ReportedUser { get; set; }

    [Required, StringLength(150)]
    public string Reason { get; set; } = string.Empty;

    [StringLength(1000)]
    public string? Description { get; set; }

    public bool IsResolved { get; set; } = false;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}