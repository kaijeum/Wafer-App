using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Wafer.Models;

public class RideSession
{
    public int Id { get; set; }

    [Required]
    public string HostUserId { get; set; } = string.Empty;
    public ApplicationUser? HostUser { get; set; }

    [Required, StringLength(150)]
    public string OriginHub { get; set; } = string.Empty;

    [Required, StringLength(150)]
    public string DestinationHub { get; set; } = string.Empty;

    public double PickupLatitude { get; set; }
    public double PickupLongitude { get; set; }
    public double DropoffLatitude { get; set; }
    public double DropoffLongitude { get; set; }

    public DateTime DepartureTime { get; set; }

    [Range(1, 6)]
    public int MaxSeats { get; set; } = 2;

    [Column(TypeName = "decimal(10,2)")]
    public decimal EstimatedTotalFare { get; set; }

    [Required, StringLength(50)]
    public string RideProvider { get; set; } = "GrabCar";

    [Required, StringLength(20)]
    public string Status { get; set; } = "Open";

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<MatchParticipant> Participants { get; set; } = new List<MatchParticipant>();
    public ICollection<ChatMessage> Messages { get; set; } = new List<ChatMessage>();
}