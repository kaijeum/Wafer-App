using System.ComponentModel.DataAnnotations;
using Wafer.Services;

namespace Wafer.Models.ViewModels;

public static class ParticipantStatus
{
    public const string Pending = "Pending";
    public const string Approved = "Approved";
    public const string Rejected = "Rejected";
    public const string Boarded = "Boarded";
}

public static class RideOptions
{
    public const string VerifiedStatus = "Verified";
    public const string StudentClassification = "Student";

    public static readonly string[] Providers =
    {
        "GrabCar",
        "GrabTaxi",
        "Green GSM",
        "inDrive",
        "JoyRide Car",
        "Angcars",
        "Maxim",
        "Metered Taxi",
        "Other"
    };
    public static readonly string[] GenderFilters = { "Female", "Male" };
}

/// <summary>A hub suggestion prepared for display (conflict midpoint or nearest safe hub).</summary>
public class RideHubSuggestion
{
    public required SafeHub Hub { get; init; }

    /// <summary>True when two different drop-off pins were reconciled; false for a plain "nearest safe hub".</summary>
    public bool IsConflict { get; init; }
    public double? ConflictMeters { get; init; }
    public double? WalkFromRoomDropoffMeters { get; init; }
    public double? WalkFromUserPinMeters { get; init; }
}

// ---------------------------------------------------------------------
// Lobby
// ---------------------------------------------------------------------

public class RideLobbyFilter
{
    [StringLength(150)]
    public string? PickupLabel { get; set; }
    public double? PickupLat { get; set; }
    public double? PickupLng { get; set; }

    [StringLength(150)]
    public string? DropoffLabel { get; set; }
    public double? DropoffLat { get; set; }
    public double? DropoffLng { get; set; }

    /// <summary>Match radius in km. Defaults to 1.0.</summary>
    public double RadiusKm { get; set; } = SafeHubService.DefaultRadiusKm;

    /// <summary>"Dropoff", "Pickup" or "Both".</summary>
    public string MatchBy { get; set; } = "Dropoff";

    /// <summary>4, 6, or null for any.</summary>
    public int? SeaterTier { get; set; }

    // Show only rooms that carry these safety rules.
    public bool VerifiedOnly { get; set; }
    public bool StudentsOnly { get; set; }
    public string? GenderFilter { get; set; }

    public bool HasPickup => PickupLat.HasValue && PickupLng.HasValue;
    public bool HasDropoff => DropoffLat.HasValue && DropoffLng.HasValue;
    public bool HasLocation => HasPickup || HasDropoff;
}

public class RideCardViewModel
{
    public int Id { get; set; }

    public string HostName { get; set; } = string.Empty;
    public string? HostAvatarUrl { get; set; }
    public bool HostVerified { get; set; }
    public double HostTrustRating { get; set; }

    public string OriginHub { get; set; } = string.Empty;
    public string DestinationHub { get; set; } = string.Empty;
    public string? ExactLandmark { get; set; }
    public DateTime DepartureTime { get; set; }

    public int SeatsFilled { get; set; }
    public int SeaterTier { get; set; }
    public decimal PerHeadFare { get; set; }

    public double? DropoffOffsetMeters { get; set; }
    public double? PickupOffsetMeters { get; set; }

    public RideHubSuggestion? Suggestion { get; set; }

    public bool RequiresHostApproval { get; set; }
    public bool VerifiedOnly { get; set; }
    public bool StudentsOnly { get; set; }
    public string? GenderFilter { get; set; }

    public bool IsMember { get; set; }
    public bool IsHost { get; set; }
    public string? IneligibleReason { get; set; }

    public bool IsFull => SeatsFilled >= SeaterTier;
}

public class RideLobbyViewModel
{
    public RideLobbyFilter Filter { get; set; } = new();
    public List<RideCardViewModel> Rides { get; set; } = new();
    public IReadOnlyList<SafeHub> Hubs { get; set; } = Array.Empty<SafeHub>();
    public bool HasSearched { get; set; }
}

// ---------------------------------------------------------------------
// Create
// ---------------------------------------------------------------------

public class CreateRideViewModel : IValidatableObject
{
    private const double MinLat = 14.30, MaxLat = 14.90, MinLng = 120.85, MaxLng = 121.25;

    [Required(ErrorMessage = "Pick an origin hub.")]
    [StringLength(150)]
    [Display(Name = "Origin hub")]
    public string OriginHub { get; set; } = string.Empty;

    [Range(MinLat, MaxLat, ErrorMessage = "Pickup must be inside Metro Manila.")]
    public double PickupLatitude { get; set; }

    [Range(MinLng, MaxLng, ErrorMessage = "Pickup must be inside Metro Manila.")]
    public double PickupLongitude { get; set; }

    [Required(ErrorMessage = "Pick a drop-off hub.")]
    [StringLength(150)]
    [Display(Name = "Drop-off area")]
    public string DestinationHub { get; set; } = string.Empty;

    [StringLength(150)]
    [Display(Name = "Exact drop-off landmark")]
    public string? ExactLandmark { get; set; }

    [Range(MinLat, MaxLat, ErrorMessage = "Drop-off must be inside Metro Manila.")]
    public double DropoffLatitude { get; set; }

    [Range(MinLng, MaxLng, ErrorMessage = "Drop-off must be inside Metro Manila.")]
    public double DropoffLongitude { get; set; }

    [Required]
    [DataType(DataType.DateTime)]
    [Display(Name = "Departure time")]
    public DateTime? DepartureTime { get; set; }

    [Display(Name = "Vehicle size")]
    public int SeaterTier { get; set; } = 4;

    [Range(1, 20000, ErrorMessage = "Enter the estimated total fare.")]
    [Display(Name = "Estimated total fare")]
    public decimal EstimatedTotalFare { get; set; }

    [Required, StringLength(50)]
    [Display(Name = "Ride provider")]
    public string RideProvider { get; set; } = "GrabCar";

    [Display(Name = "Host approves each joiner")]
    public bool RequiresHostApproval { get; set; }

    [Display(Name = "Verified Wayfriends only")]
    public bool VerifiedOnly { get; set; }

    [Display(Name = "Students only")]
    public bool StudentsOnly { get; set; }

    [Display(Name = "Gender filter")]
    public string? GenderFilter { get; set; }

    public decimal PerHeadFare => SeaterTier > 0 ? Math.Round(EstimatedTotalFare / SeaterTier, 2) : 0;

    // Populated by the controller for the form.
    public IReadOnlyList<SafeHub> Hubs { get; set; } = Array.Empty<SafeHub>();

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (SeaterTier != 4 && SeaterTier != 6)
        {
            yield return new ValidationResult("Choose a 4-seater or 6-seater.", new[] { nameof(SeaterTier) });
        }

        if (!string.IsNullOrEmpty(GenderFilter) && !RideOptions.GenderFilters.Contains(GenderFilter))
        {
            yield return new ValidationResult("Invalid gender filter.", new[] { nameof(GenderFilter) });
        }

        if (!RideOptions.Providers.Contains(RideProvider))
        {
            yield return new ValidationResult("Choose a ride provider from the list.", new[] { nameof(RideProvider) });
        }

        if (DepartureTime.HasValue && DepartureTime.Value < DateTime.Now.AddMinutes(-5))
        {
            yield return new ValidationResult("Departure time can't be in the past.", new[] { nameof(DepartureTime) });
        }
    }
}

// ---------------------------------------------------------------------
// Details
// ---------------------------------------------------------------------

public class RideParticipantViewModel
{
    public int ParticipantId { get; set; }
    public string UserId { get; set; } = string.Empty;
    public string FullName { get; set; } = string.Empty;
    public string? AvatarUrl { get; set; }
    public bool IsVerified { get; set; }
    public string Classification { get; set; } = string.Empty;
    public double TrustRating { get; set; }
    public string Status { get; set; } = ParticipantStatus.Pending;
    public bool IsHost { get; set; }
    public decimal SplitAmount { get; set; }
}

public class RideDetailsViewModel
{
    public int Id { get; set; }

    public string HostName { get; set; } = string.Empty;
    public string OriginHub { get; set; } = string.Empty;
    public string DestinationHub { get; set; } = string.Empty;
    public string? ExactLandmark { get; set; }
    public double PickupLatitude { get; set; }
    public double PickupLongitude { get; set; }
    public double DropoffLatitude { get; set; }
    public double DropoffLongitude { get; set; }
    public DateTime DepartureTime { get; set; }
    public string RideProvider { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;

    public int SeaterTier { get; set; }
    public int SeatsFilled { get; set; }
    public decimal EstimatedTotalFare { get; set; }
    public decimal PerHeadFare { get; set; }

    public bool RequiresHostApproval { get; set; }
    public bool VerifiedOnly { get; set; }
    public bool StudentsOnly { get; set; }
    public string? GenderFilter { get; set; }

    // Role of the current viewer.
    public bool IsHost { get; set; }
    public string? ViewerStatus { get; set; }
    public bool IsMember => ViewerStatus is ParticipantStatus.Approved or ParticipantStatus.Boarded;
    public int? ViewerParticipantId { get; set; }
    public string? IneligibleReason { get; set; }

    // Member-only data (null/empty when the viewer is not an approved member).
    public string? PartyCode { get; set; }
    public string? BoardingPin { get; set; }          // host only
    public string? BookingReferenceCode { get; set; } // approved members + host

    public RideHubSuggestion? Suggestion { get; set; }

    // Viewer's own searched drop-off pin (when arriving from the lobby).
    public double? UserDropoffLat { get; set; }
    public double? UserDropoffLng { get; set; }

    public List<RideParticipantViewModel> Participants { get; set; } = new();
    public List<RideParticipantViewModel> PendingQueue { get; set; } = new();

    public bool IsFull => SeatsFilled >= SeaterTier;
    public int OpenSeats => Math.Max(SeaterTier - SeatsFilled, 0);
    public bool CanJoin => !IsHost && ViewerStatus is null && IneligibleReason is null && !IsFull && Status == "Open";
}
