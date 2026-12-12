using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Wafer.Models;

public class MatchParticipant
{
    public int Id { get; set; }

    public int RideSessionId { get; set; }
    public RideSession? RideSession { get; set; }

    [Required]
    public string PassengerUserId { get; set; } = string.Empty;
    public ApplicationUser? PassengerUser { get; set; }

    [Column(TypeName = "decimal(10,2)")]
    public decimal SplitAmount { get; set; }

    [Required, StringLength(20)]
    public string Status { get; set; } = "Pending";

    [StringLength(10)]
    public string ChosenSeat { get; set; } = "R2";

    [StringLength(20)]
    public string PaymentMethod { get; set; } = "Wallet";

    public double? CurrentCrumbLat { get; set; }
    public double? CurrentCrumbLng { get; set; }

    public DateTime JoinedAt { get; set; } = DateTime.UtcNow;
}