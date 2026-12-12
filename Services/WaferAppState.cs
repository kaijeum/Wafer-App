namespace Wafer.Services;

// Lightweight DTOs / View models used across controllers and views.
// All runtime data is persisted in SQLite/SQL Server via ApplicationDbContext (zero mock data).
public class WaferAppState
{
}

public class UserProfileData
{
    public string Id { get; set; } = "";
    public string FullName { get; set; } = "";
    public string FirstName { get; set; } = "";
    public string Handle { get; set; } = "";
    public string Bio { get; set; } = "";
    public string SchoolOrCompany { get; set; } = "";
    public string Location { get; set; } = "";
    public double PickupLat { get; set; } = 14.5995;
    public double PickupLng { get; set; } = 121.0114;
    public string Destination { get; set; } = "Sampaloc, Manila";
    public double DestLat { get; set; } = 14.6095;
    public double DestLng { get; set; } = 120.9917;
    public double SearchRadiusKm { get; set; } = 1.8;
    public string HomeAddress { get; set; } = "";
    public string WorkAddress { get; set; } = "";
    public string SavedPlaceAddress { get; set; } = "";
    public string Mbti { get; set; } = "";
    public string Zodiac { get; set; } = "";
    public string VerificationStatus { get; set; } = "Pending";
    public double TrustRating { get; set; } = 5.0;
    public string? AvatarUrl { get; set; }
    public List<string> Interests { get; set; } = new() { "Carpooling", "Commuting" };
}

public class RidePartyItem
{
    public int Id { get; set; }
    public string HostId { get; set; } = "";
    public string HostName { get; set; } = "";
    public string HostInitials { get; set; } = "";
    public string HostMbti { get; set; } = "";
    public string Origin { get; set; } = "";
    public double OriginLat { get; set; }
    public double OriginLng { get; set; }
    public string Destination { get; set; } = "";
    public double DestLat { get; set; }
    public double DestLng { get; set; }
    public string VehicleLabel { get; set; } = "";
    public int SeaterTier { get; set; } = 4;
    public string DistanceLabel { get; set; } = "";
    public int DistanceMeters { get; set; }
    public int MatchScore { get; set; }
    public string BadgeText { get; set; } = "OPEN";
    public bool IsUrgent { get; set; }
    public int SeatsAvailable { get; set; }
    public decimal EstimatedFare { get; set; }
    public decimal SplitFare { get; set; }
    public decimal CurrentSplitFare { get; set; }
    public string DepartureLabel { get; set; } = "";
    public string PartyCode { get; set; } = "";
    public List<string> TakenSeats { get; set; } = new();
    public string Preference { get; set; } = "Anyone";
    public string Notes { get; set; } = "";
    public bool Joined { get; set; }
    public bool IsHost { get; set; }
}

public class ActivePartyRoom
{
    public int Id { get; set; }
    public bool HasActiveParty { get; set; }
    public bool IsHost { get; set; }
    public string HostName { get; set; } = "";
    public string Origin { get; set; } = "";
    public double OriginLat { get; set; } = 14.5995;
    public double OriginLng { get; set; } = 121.0114;
    public string Destination { get; set; } = "";
    public double DestLat { get; set; } = 14.6095;
    public double DestLng { get; set; } = 120.9917;
    public double DistanceKm { get; set; }
    public int EstimatedDurationMins { get; set; }
    public decimal EstimatedFare { get; set; }
    public decimal SplitFare { get; set; }
    public int SeaterTier { get; set; } = 4;
    public int MaxPassengers { get; set; } = 4;
    public string ChosenSeat { get; set; } = "L2";
    public string Passcode { get; set; } = "";
    public string Status { get; set; } = "Open";
    public int LuggageCount { get; set; }
    public string Preference { get; set; } = "";
    public string Notes { get; set; } = "";
    public List<JoinRequestItem> Requests { get; set; } = new();
}

public class JoinRequestItem
{
    public int Id { get; set; }
    public string UserId { get; set; } = "";
    public string Name { get; set; } = "";
    public string Initials { get; set; } = "";
    public string Mbti { get; set; } = "";
    public string ChosenSeat { get; set; } = "";
    public string PaymentMethod { get; set; } = "Wallet";
    public string Status { get; set; } = "Accepted";
}

public class ChatThreadItem
{
    public string Id { get; set; } = "";
    public int RideSessionId { get; set; }
    public string Title { get; set; } = "";
    public string MembersHeader { get; set; } = "";
    public string VehicleLabel { get; set; } = "";
    public string PartyCode { get; set; } = "";
    public string AvatarInitials { get; set; } = "";
    public string AvatarBg { get; set; } = "#521908";
    public bool IsSpam { get; set; }
    public bool IsHighlighted { get; set; }
    public List<ChatBubbleItem> Messages { get; set; } = new();
}

public class ChatBubbleItem
{
    public string SenderId { get; set; } = "";
    public string SenderName { get; set; } = "";
    public string Initials { get; set; } = "";
    public string Content { get; set; } = "";
    public bool IsMine { get; set; }
    public string TimeLabel { get; set; } = "";
}

public class WayfriendPublicProfile
{
    public string Id { get; set; } = "";
    public string FullName { get; set; } = "";
    public string Handle { get; set; } = "";
    public string Bio { get; set; } = "";
    public string Initials { get; set; } = "";
    public string AccountAge { get; set; } = "";
    public string Zodiac { get; set; } = "";
    public string Mbti { get; set; } = "";
    public string SchoolOrCompany { get; set; } = "";
    public string Location { get; set; } = "";
    public List<string> Interests { get; set; } = new();
    public double OverallRating { get; set; }
    public double Punctuality { get; set; }
    public double Attitude { get; set; }
    public double Responsiveness { get; set; }
    public List<MomentPost> Moments { get; set; } = new();
    public bool IsOwnProfile { get; set; } = false;
}

public class MomentPost
{
    public int Id { get; set; }
    public string AuthorHandle { get; set; } = "";
    public string Content { get; set; } = "";
    public int Likes { get; set; }
    public int Comments { get; set; }
    public int Shares { get; set; }
    public bool IsLiked { get; set; }
    public string AccentEmoji { get; set; } = "✨";
}

public class RideActivityItem
{
    public int Id { get; set; }
    public string Title { get; set; } = "";
    public string VehicleLabel { get; set; } = "";
    public string DateLabel { get; set; } = "";
    public string Status { get; set; } = "";
    public decimal SplitAmount { get; set; }
    public string PartyCode { get; set; } = "";
    public string BoardingPin { get; set; } = "";
    public string ThreadId { get; set; } = "";
}
