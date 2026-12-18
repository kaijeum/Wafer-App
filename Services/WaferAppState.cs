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
    public string GenderPreference { get; set; } = "Anyone";
    public string Zodiac { get; set; } = "";
    public string VerificationStatus { get; set; } = "Pending";
    public bool HasSubmittedId { get; set; }
    public double TrustRating { get; set; } = 0.0;
    public int ReviewCount { get; set; } = 0;
    public string? AvatarUrl { get; set; }
    public decimal WalletBalance { get; set; }
    public bool TermsAccepted { get; set; }
    public int? ActiveRideId { get; set; }
    public string? ActivePartyCode { get; set; }
    public string? ActiveRideStatus { get; set; }
    public string? ActiveRideDestination { get; set; }
    public List<string> Interests { get; set; } = new() { "Carpooling", "Commuting" };
}

public class PartyMemberItem
{
    public string UserId { get; set; } = "";
    public string FullName { get; set; } = "";
    public string FirstName { get; set; } = "";
    public string Initials { get; set; } = "";
    public string Destination { get; set; } = "";
    public string Mbti { get; set; } = "";
    public string Gender { get; set; } = "";
    public string GenderPreference { get; set; } = "Anyone";
    public string Seat { get; set; } = "";
    public bool IsHost { get; set; }
    public bool HasBooked { get; set; }
    public string? BookedAtLabel { get; set; }
    public bool HasBoarded { get; set; }
    public string? BoardedAtLabel { get; set; }
    public string AvatarBg { get; set; } = "#521908";
    public string? AvatarUrl { get; set; }
}

public class RidePartyItem
{
    public int Id { get; set; }
    public string HostId { get; set; } = "";
    public string HostName { get; set; } = "";
    public string HostInitials { get; set; } = "";
    public string? HostAvatarUrl { get; set; }
    public string HostMbti { get; set; } = "";
    public string Origin { get; set; } = "";
    public double OriginLat { get; set; }
    public double OriginLng { get; set; }
    public string Destination { get; set; } = "";
    public double DestLat { get; set; }
    public double DestLng { get; set; }
    public string VehicleLabel { get; set; } = "";
    public int SeaterTier { get; set; } = 4;
    public int OccupiedSeats { get; set; } = 1;
    public string DistanceLabel { get; set; } = "";
    public int DistanceMeters { get; set; }
    public int MatchScore { get; set; }
    public string BadgeText { get; set; } = "OPEN";
    public bool IsUrgent { get; set; }
    public int SeatsAvailable { get; set; }
    public decimal EstimatedFare { get; set; }
    public decimal PeakHighFare { get; set; }
    public decimal SplitFare { get; set; }
    public decimal SplitFareHigh { get; set; }
    public decimal CurrentSplitFare { get; set; }
    public string DepartureLabel { get; set; } = "";
    public string DepartureTimeUtc { get; set; } = "";
    public int ProximityMinutes { get; set; }
    public string ProximityLabel { get; set; } = "";
    public string BookingUrgency { get; set; } = "Urgent";
    public bool RequiresHostApproval { get; set; }
    public bool InRadius { get; set; } = true;
    public bool IsCompatible { get; set; } = true;
    public string? IncompatibilityReason { get; set; }
    public string PartyCode { get; set; } = "";
    public List<string> TakenSeats { get; set; } = new();
    public List<PartyMemberItem> Members { get; set; } = new();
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
    public decimal PeakHighFare { get; set; }
    public decimal SplitFare { get; set; }
    public decimal SplitFareHigh { get; set; }
    public int SeaterTier { get; set; } = 4;
    public int MaxPassengers { get; set; } = 4;
    public string ChosenSeat { get; set; } = "L2";
    public string Passcode { get; set; } = "";
    public string BoardingPin { get; set; } = "";
    public string? BookingReferenceCode { get; set; }
    public string RideProvider { get; set; } = "GrabCar";
    public string Status { get; set; } = "Open";
    public string RideStatusDisplay { get; set; } = "Searching";
    public int RideStageIndex { get; set; } = 0;
    public string BookingUrgency { get; set; } = "Urgent";
    public string DepartureLabel { get; set; } = "Leaving now";
    public string DepartureTimeUtc { get; set; } = "";
    public int ProximityMinutes { get; set; }
    public string ProximityLabel { get; set; } = "";
    public bool RequiresHostApproval { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public int LuggageCount { get; set; }
    public string Preference { get; set; } = "";
    public string Notes { get; set; } = "";
    public int OccupiedSeats { get; set; } = 1;
    public bool CurrentUserHasBooked { get; set; }
    public bool CurrentUserHasBoarded { get; set; }
    public int BookedCount { get; set; }
    public int BoardedCount { get; set; }
    public bool IsMatchCompleted => HasActiveParty && (OccupiedSeats >= SeaterTier || Status is "Matched" or "BookingConfirmed" or "Boarded" or "Completed");
    public List<PartyMemberItem> ConfirmedMembers { get; set; } = new();
    public List<JoinRequestItem> Requests { get; set; } = new();
}

public class JoinRequestItem
{
    public int Id { get; set; }
    public string UserId { get; set; } = "";
    public string Name { get; set; } = "";
    public string Initials { get; set; } = "";
    public string? AvatarUrl { get; set; }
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
    public string? AvatarUrl { get; set; }
    public string AvatarBg { get; set; } = "#521908";
    public bool IsSpam { get; set; }
    public bool IsDirectMessage { get; set; }
    public string OtherUserId { get; set; } = "";
    public bool IsGroupChat { get; set; }
    public List<string> GroupInitials { get; set; } = new();
    public bool IsHighlighted { get; set; }
    public string PartyStatus { get; set; } = "Open";
    public string RideStatusDisplay { get; set; } = "Searching";
    public int RideStageIndex { get; set; } = 0;
    public string Origin { get; set; } = "";
    public string Destination { get; set; } = "";
    public int SeaterTier { get; set; } = 4;
    public string RideProvider { get; set; } = "GrabCar";
    public string BoardingPin { get; set; } = "";
    public string? BookingReferenceCode { get; set; }
    public string DepartureLabel { get; set; } = "";
    public string DepartureTimeUtc { get; set; } = "";
    public string BookingUrgency { get; set; } = "Urgent";
    public decimal EstimatedTotalFare { get; set; }
    public decimal SplitFare { get; set; }
    public bool IsHost { get; set; }
    public bool CurrentUserHasBooked { get; set; }
    public bool CurrentUserHasBoarded { get; set; }
    public int BookedCount { get; set; }
    public int BoardedCount { get; set; }
    public DateTime LastActivityUtc { get; set; } = DateTime.UtcNow;
    public List<PartyMemberItem> Members { get; set; } = new();
    public Dictionary<string, int> KickVoteCounts { get; set; } = new();
    public List<string> MyKickVotes { get; set; } = new();
    public List<ChatBubbleItem> Messages { get; set; } = new();
}

public class ChatBubbleItem
{
    public int Id { get; set; }
    public string SenderId { get; set; } = "";
    public string SenderName { get; set; } = "";
    public string Initials { get; set; } = "";
    public string? AvatarUrl { get; set; }
    public bool IsSystem { get; set; }
    public bool IsUnsent { get; set; }
    public string Content { get; set; } = "";
    public string? AttachmentUrl { get; set; }
    public string? AttachmentType { get; set; }
    public string? AttachmentName { get; set; }
    public int? ReplyToMessageId { get; set; }
    public string? ReplyToSenderName { get; set; }
    public string? ReplyToPreview { get; set; }
    public Dictionary<string, List<string>> Reactions { get; set; } = new();
    public bool IsMine { get; set; }
    public string TimeLabel { get; set; } = "";
    public DateTime SentAtUtc { get; set; } = DateTime.UtcNow;
    public List<SeenUserInfo> SeenBy { get; set; } = new();
}

public class SeenUserInfo
{
    public string UserId { get; set; } = "";
    public string FullName { get; set; } = "";
    public string Initials { get; set; } = "";
    public string? AvatarUrl { get; set; }
}

public class WayfriendPublicProfile
{
    public string Id { get; set; } = "";
    public string FullName { get; set; } = "";
    public string Handle { get; set; } = "";
    public string Bio { get; set; } = "";
    public string Initials { get; set; } = "";
    public string? AvatarUrl { get; set; }
    public string VerificationStatus { get; set; } = "Pending";
    public int RidesCount { get; set; }
    public string AccountAge { get; set; } = "";
    public string Zodiac { get; set; } = "";
    public string Mbti { get; set; } = "";
    public string SchoolOrCompany { get; set; } = "";
    public string Location { get; set; } = "";
    public List<string> Interests { get; set; } = new();
    public double OverallRating { get; set; }
    public int ReviewCount { get; set; }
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
    public string Mood { get; set; } = "vibes";
    public string? ImageUrl { get; set; }
    public string TimeLabel { get; set; } = "";
    public List<MomentCommentItem> CommentItems { get; set; } = new();
}

public class MomentCommentItem
{
    public int Id { get; set; }
    public string AuthorId { get; set; } = "";
    public string AuthorName { get; set; } = "";
    public string AuthorHandle { get; set; } = "";
    public string? AuthorAvatarUrl { get; set; }
    public string Content { get; set; } = "";
    public string TimeLabel { get; set; } = "";
}

public class RideActivityItem
{
    public int Id { get; set; }
    public string Origin { get; set; } = "";
    public string Destination { get; set; } = "";
    public string Title { get; set; } = "";
    public string VehicleLabel { get; set; } = "";
    public string DateLabel { get; set; } = "";
    public string DepartureLabel { get; set; } = "";
    public string DepartureTimeUtc { get; set; } = "";
    public string Status { get; set; } = "";
    public string RideStatusDisplay { get; set; } = "";
    public bool HasBooked { get; set; }
    public bool HasBoarded { get; set; }
    public decimal SplitAmount { get; set; }
    public string PartyCode { get; set; } = "";
    public string BoardingPin { get; set; } = "";
    public string ThreadId { get; set; } = "";
}
