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

    [Range(4, 6)]
    public int MaxSeats { get; set; } = 4;

    [Column(TypeName = "decimal(10,2)")]
    public decimal EstimatedTotalFare { get; set; }

    [Required, StringLength(50)]
    public string RideProvider { get; set; } = "GrabCar";

    [Required, StringLength(30)]
    public string Status { get; set; } = "Open";

    [StringLength(12)]
    public string PartyCode { get; set; } = string.Empty;

    [StringLength(6)]
    public string BoardingPin { get; set; } = string.Empty;

    public bool RequiresHostApproval { get; set; } = false;

    public bool VerifiedOnly { get; set; } = false;

    public bool StudentsOnly { get; set; } = false;

    [StringLength(30)]
    public string? GenderFilter { get; set; }

    [StringLength(50)]
    public string? BookingReferenceCode { get; set; }

    [StringLength(150)]
    public string? ExactLandmark { get; set; }

    [Range(4, 6)]
    public int SeaterTier { get; set; } = 4;

    [StringLength(10)]
    public string HostSeat { get; set; } = "L2";

    public bool HostBooked { get; set; } = false;
    public DateTime? HostBookedAt { get; set; }

    public bool HostBoarded { get; set; } = false;
    public DateTime? HostBoardedAt { get; set; }

    public int LuggageCount { get; set; } = 1;

    [StringLength(250)]
    public string? Notes { get; set; }

    [StringLength(20)]
    public string BookingUrgency { get; set; } = "Urgent";

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<MatchParticipant> Participants { get; set; } = new List<MatchParticipant>();
    public ICollection<ChatMessage> Messages { get; set; } = new List<ChatMessage>();
}