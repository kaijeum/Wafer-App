using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Wafer.Models;

public class WalletTransaction
{
    public int Id { get; set; }

    [Required]
    public string UserId { get; set; } = string.Empty;
    public ApplicationUser? User { get; set; }

    [Required, StringLength(30)]
    public string Type { get; set; } = "TopUp"; // TopUp, RideSplit, TransferOut, TransferIn

    [Required, StringLength(300)]
    public string Title { get; set; } = string.Empty;

    [StringLength(160)]
    public string ChannelOrNote { get; set; } = string.Empty;

    [StringLength(24)]
    public string ReferenceCode { get; set; } = string.Empty;

    [Column(TypeName = "decimal(10,2)")]
    public decimal Amount { get; set; } // positive for credit, negative for debit

    [Column(TypeName = "decimal(10,2)")]
    public decimal BalanceAfter { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
