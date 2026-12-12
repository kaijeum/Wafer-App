using System.Collections.Concurrent;

namespace Wafer.Services;

public class WaferAppState
{
    public UserProfileData CurrentUser { get; set; } = new()
    {
        Id = "dev-user-1",
        FullName = "Prince Lee",
        FirstName = "Prince",
        Handle = "@adx.znz__",
        Bio = "kamukha ko si keonho :)",
        SchoolOrCompany = "Polytechnic University of the Philippines",
        Location = "Anonas St, Sta. Mesa, Manila, Philippines",
        PickupLat = 14.5995,
        PickupLng = 121.0114,
        Destination = "Sampaloc, Manila",
        DestLat = 14.6095,
        DestLng = 120.9917,
        SearchRadiusKm = 1.8,
        HomeAddress = "Pureza, Sta. Mesa, Manila",
        WorkAddress = "Polytechnic University of the Philippines, Sta. Mesa",
        SavedPlaceAddress = "SM City Sta. Mesa, Quezon City",
        Mbti = "ENFP",
        Zodiac = "Gemini",
        VerificationStatus = "Verified",
        TrustRating = 9.4,
        Interests = new List<string> { "Coffee", "Playlists", "Carpooling", "Photography" }
    };

    public List<RidePartyItem> Parties { get; } = new()
    {
        new RidePartyItem
        {
            Id = 1,
            HostId = "tina",
            HostName = "Tina Moorean",
            HostInitials = "TM",
            HostMbti = "ENTP",
            Origin = "Teresa St, Sta. Mesa, Manila",
            OriginLat = 14.5982,
            OriginLng = 121.0095,
            Destination = "Pureza LRT-2, Manila",
            DestLat = 14.6016,
            DestLng = 121.0052,
            VehicleLabel = "4-Seater Grab",
            SeaterTier = 4,
            DistanceLabel = "250M AWAY FROM YOU!",
            DistanceMeters = 250,
            BadgeText = "URGENT",
            IsUrgent = true,
            SeatsAvailable = 1,
            EstimatedFare = 95m,
            SplitFare = 32m,
            DepartureLabel = "Leaving now",
            PartyCode = "TM3310",
            TakenSeats = new List<string> { "L1", "L2" },
            Preference = "Anyone",
            Notes = "Quick hop to Pureza LRT!",
            MapX = 63,
            MapY = 47
        },
        new RidePartyItem
        {
            Id = 2,
            HostId = "cathy",
            HostName = "Cathy Fukiko",
            HostInitials = "CF",
            HostMbti = "INFJ",
            Origin = "Anonas St, Sta. Mesa, Manila",
            OriginLat = 14.6022,
            OriginLng = 121.0138,
            Destination = "Sampaloc, Manila",
            DestLat = 14.6095,
            DestLng = 120.9917,
            VehicleLabel = "4-Seater Grab",
            SeaterTier = 4,
            DistanceLabel = "400M AWAY FROM YOU!",
            DistanceMeters = 400,
            BadgeText = "UPCOMING",
            IsUrgent = false,
            SeatsAvailable = 2,
            EstimatedFare = 142m,
            SplitFare = 48m,
            DepartureLabel = "In 8 mins",
            PartyCode = "CF8421",
            TakenSeats = new List<string> { "L1" },
            Preference = "Only Women",
            Notes = "Chill ride, bringing iced coffee.",
            MapX = 48,
            MapY = 21
        },
        new RidePartyItem
        {
            Id = 3,
            HostId = "malou",
            HostName = "Malou Wang",
            HostInitials = "MW",
            HostMbti = "ISTJ",
            Origin = "Pureza LRT Station, Manila",
            OriginLat = 14.6016,
            OriginLng = 121.0052,
            Destination = "PUP Main Gate, Sta. Mesa",
            DestLat = 14.5979,
            DestLng = 121.0108,
            VehicleLabel = "6-Seater Grab",
            SeaterTier = 6,
            DistanceLabel = "720M AWAY FROM YOU!",
            DistanceMeters = 720,
            BadgeText = "URGENT",
            IsUrgent = true,
            SeatsAvailable = 3,
            EstimatedFare = 112m,
            SplitFare = 28m,
            DepartureLabel = "Leaving in 4 mins",
            PartyCode = "MW9024",
            TakenSeats = new List<string> { "L1", "M1" },
            Preference = "Students only",
            Notes = "Waiting near Pureza 7-Eleven.",
            MapX = 20,
            MapY = 44
        },
        new RidePartyItem
        {
            Id = 4,
            HostId = "bini",
            HostName = "Bini Lat",
            HostInitials = "BL",
            HostMbti = "ENFJ",
            Origin = "V. Mapa LRT-2 Station, Manila",
            OriginLat = 14.6040,
            OriginLng = 121.0172,
            Destination = "Mendiola Peace Arch, Manila",
            DestLat = 14.5993,
            DestLng = 120.9922,
            VehicleLabel = "4-Seater Grab",
            SeaterTier = 4,
            DistanceLabel = "800M AWAY FROM YOU!",
            DistanceMeters = 800,
            BadgeText = "UPCOMING",
            IsUrgent = false,
            SeatsAvailable = 2,
            EstimatedFare = 148m,
            SplitFare = 49m,
            DepartureLabel = "In 10 mins",
            PartyCode = "BL5521",
            TakenSeats = new List<string> { "L1", "R2" },
            Preference = "Anyone",
            Notes = "Heading straight down Legarda!",
            MapX = 72,
            MapY = 30
        },
        new RidePartyItem
        {
            Id = 5,
            HostId = "dina",
            HostName = "Dina Ligo",
            HostInitials = "DL",
            HostMbti = "ISFP",
            Origin = "SM City Sta. Mesa, Quezon City",
            OriginLat = 14.6042,
            OriginLng = 121.0191,
            Destination = "Cubao Araneta City, QC",
            DestLat = 14.6208,
            DestLng = 121.0531,
            VehicleLabel = "6-Seater Grab",
            SeaterTier = 6,
            DistanceLabel = "980M AWAY FROM YOU!",
            DistanceMeters = 980,
            BadgeText = "UPCOMING",
            IsUrgent = false,
            SeatsAvailable = 4,
            EstimatedFare = 206m,
            SplitFare = 42m,
            DepartureLabel = "In 15 mins",
            PartyCode = "DL7734",
            TakenSeats = new List<string> { "L1", "M1" },
            Preference = "Same sex as you",
            Notes = "Pickup by SM Main Entrance.",
            MapX = 80,
            MapY = 26
        },
        new RidePartyItem
        {
            Id = 6,
            HostId = "cathy",
            HostName = "Julian Arceno",
            HostInitials = "JA",
            HostMbti = "ENFP",
            Origin = "Nagtahan Rotonda, Sampaloc",
            OriginLat = 14.5988,
            OriginLng = 120.9972,
            Destination = "UST España Gate, Manila",
            DestLat = 14.6098,
            DestLng = 120.9893,
            VehicleLabel = "4-Seater Grab",
            SeaterTier = 4,
            DistanceLabel = "1.5KM AWAY FROM YOU!",
            DistanceMeters = 1530,
            BadgeText = "URGENT",
            IsUrgent = true,
            SeatsAvailable = 2,
            EstimatedFare = 129m,
            SplitFare = 43m,
            DepartureLabel = "Leaving in 5 mins",
            PartyCode = "JA4412",
            TakenSeats = new List<string> { "L1" },
            Preference = "Anyone",
            Notes = "Splitting toll & quick dropoff along Lacson.",
            MapX = 28,
            MapY = 58
        },
        new RidePartyItem
        {
            Id = 7,
            HostId = "lovely",
            HostName = "Lovely Rose",
            HostInitials = "LR",
            HostMbti = "INTJ",
            Origin = "UST España Blvd, Sampaloc",
            OriginLat = 14.6111,
            OriginLng = 120.9885,
            Destination = "DLSU Taft Ave, Malate",
            DestLat = 14.5648,
            DestLng = 120.9932,
            VehicleLabel = "4-Seater Grab",
            SeaterTier = 4,
            DistanceLabel = "2.8KM AWAY FROM YOU!",
            DistanceMeters = 2800,
            BadgeText = "UPCOMING",
            IsUrgent = false,
            SeatsAvailable = 2,
            EstimatedFare = 224m,
            SplitFare = 75m,
            DepartureLabel = "In 18 mins",
            PartyCode = "LR8820",
            TakenSeats = new List<string> { "L1" },
            Preference = "Only Women",
            Notes = "Playlist ready, AC cool!",
            MapX = 18,
            MapY = 18
        },
        new RidePartyItem
        {
            Id = 8,
            HostId = "malou",
            HostName = "Kian Fregoso",
            HostInitials = "KF",
            HostMbti = "ENTP",
            Origin = "Robinsons Magnolia, New Manila",
            OriginLat = 14.6143,
            OriginLng = 121.0378,
            Destination = "Ortigas Center, Pasig",
            DestLat = 14.5869,
            DestLng = 121.0567,
            VehicleLabel = "6-Seater Grab",
            SeaterTier = 6,
            DistanceLabel = "3.3KM AWAY FROM YOU!",
            DistanceMeters = 3300,
            BadgeText = "UPCOMING",
            IsUrgent = false,
            SeatsAvailable = 3,
            EstimatedFare = 248m,
            SplitFare = 62m,
            DepartureLabel = "In 20 mins",
            PartyCode = "KN7741",
            TakenSeats = new List<string> { "L1", "L2" },
            Preference = "Anyone",
            Notes = "Extra trunk space for bags.",
            MapX = 88,
            MapY = 14
        },
        new RidePartyItem
        {
            Id = 9,
            HostId = "tina",
            HostName = "Martin Reyes",
            HostInitials = "MR",
            HostMbti = "ESTJ",
            Origin = "Araneta City Gateway, Cubao",
            OriginLat = 14.6213,
            OriginLng = 121.0531,
            Destination = "Ayala Triangle Gardens, Makati",
            DestLat = 14.5547,
            DestLng = 121.0244,
            VehicleLabel = "6-Seater Grab",
            SeaterTier = 6,
            DistanceLabel = "5.1KM AWAY FROM YOU!",
            DistanceMeters = 5100,
            BadgeText = "UPCOMING",
            IsUrgent = false,
            SeatsAvailable = 4,
            EstimatedFare = 344m,
            SplitFare = 69m,
            DepartureLabel = "In 25 mins",
            PartyCode = "MT2091",
            TakenSeats = new List<string> { "L1" },
            Preference = "Anyone",
            Notes = "EDSA express commute to Makati CBD.",
            MapX = 94,
            MapY = 10
        }
    };

    public ActivePartyRoom HostedParty { get; set; } = new()
    {
        Id = 101,
        Origin = "Anonas St, Sta. Mesa, Manila",
        OriginLat = 14.5995,
        OriginLng = 121.0114,
        Destination = "Sampaloc, Manila",
        DestLat = 14.6095,
        DestLng = 120.9917,
        DistanceKm = 2.6,
        EstimatedDurationMins = 10,
        EstimatedFare = 134m,
        SplitFare = 34m,
        SeaterTier = 4,
        MaxPassengers = 4,
        ChosenSeat = "L2",
        Passcode = "PXYNH2D12",
        LuggageCount = 1,
        Preference = "Same sex as you",
        Notes = "Leaving right after class!",
        Requests = new List<JoinRequestItem>
        {
            new() { Id = 1, UserId = "cathy", Name = "Cathy Fukiko", Initials = "CF", Mbti = "INFJ", Status = "Pending" },
            new() { Id = 2, UserId = "bini", Name = "Bini Lat", Initials = "BL", Mbti = "ENFJ", Status = "Pending" },
            new() { Id = 3, UserId = "dina", Name = "Dina Ligo", Initials = "DL", Mbti = "ISFP", Status = "Pending" }
        }
    };

    public List<ChatThreadItem> Threads { get; } = new()
    {
        new ChatThreadItem
        {
            Id = "jaxsjn12",
            Title = "Santino and Wayfriends",
            MembersHeader = "James, Julian, Kian, Santino",
            VehicleLabel = "4-Seater Grab",
            PartyCode = "JAXSJN12",
            AvatarInitials = "SW",
            AvatarBg = "#823919",
            IsSpam = false,
            IsHighlighted = true,
            Messages = new List<ChatBubbleItem>
            {
                new() { SenderId = "james", SenderName = "James Silvero", Initials = "JS", Content = "Hello, guys! D2 na me, wer na u?", IsMine = false, TimeLabel = "9:34 AM" },
                new() { SenderId = "dev-user-1", SenderName = "Prince Lee", Initials = "PL", Content = "San?", IsMine = true, TimeLabel = "9:35 AM" },
                new() { SenderId = "james", SenderName = "James Silvero", Initials = "JS", Content = "Ala ka bang mapa?", IsMine = false, TimeLabel = "9:36 AM" },
                new() { SenderId = "dev-user-1", SenderName = "Prince Lee", Initials = "PL", Content = "Darating", IsMine = true, TimeLabel = "9:37 AM" },
                new() { SenderId = "santino", SenderName = "Santino Joaquin", Initials = "SJ", Content = "2pts po kay Julian, bingi yung mata ta's may ubo sa utak kausap", IsMine = false, TimeLabel = "9:38 AM" },
                new() { SenderId = "dev-user-1", SenderName = "Prince Lee", Initials = "PL", Content = "2pts kay Kian", IsMine = true, TimeLabel = "9:39 AM" },
                new() { SenderId = "kian", SenderName = "Kian Fregoso", Initials = "KF", Content = "Lala damay sibilyan, ba't ako?", IsMine = false, TimeLabel = "9:40 AM" },
                new() { SenderId = "dev-user-1", SenderName = "Prince Lee", Initials = "PL", Content = "Basta", IsMine = true, TimeLabel = "9:41 AM" }
            }
        },
        new ChatThreadItem
        {
            Id = "kian-group",
            Title = "Kian and Wayfriends",
            MembersHeader = "Kian, Martin, Prince",
            VehicleLabel = "4-Seater Grab",
            PartyCode = "KN7741",
            AvatarInitials = "KW",
            AvatarBg = "#CA7B42",
            IsSpam = false,
            Messages = new List<ChatBubbleItem>
            {
                new() { SenderId = "kian", SenderName = "Kian Fregoso", Initials = "KF", Content = "Sino nagbulsa ng sukli ko? Aigoo jinjja micheo saram, pungkwek-kwek ko pa 'yun eh.", IsMine = false, TimeLabel = "Yesterday" }
            }
        },
        new ChatThreadItem
        {
            Id = "martin-group",
            Title = "Martin and Wayfriends",
            MembersHeader = "Martin, Cathy, Prince",
            VehicleLabel = "6-Seater Grab",
            PartyCode = "MT2091",
            AvatarInitials = "MW",
            AvatarBg = "#521908",
            IsSpam = false,
            Messages = new List<ChatBubbleItem>
            {
                new() { SenderId = "martin", SenderName = "Martin Reyes", Initials = "MR", Content = "Sa'n na po kayo? I'm in serious mode rn, ang tagal niyo po. Saang lupalop na po ba kayo?", IsMine = false, TimeLabel = "Yesterday" }
            }
        },
        new ChatThreadItem
        {
            Id = "julian-group",
            Title = "Julian and Wayfriends",
            MembersHeader = "Julian, Malou, Prince",
            VehicleLabel = "4-Seater Grab",
            PartyCode = "JL4412",
            AvatarInitials = "JW",
            AvatarBg = "#9E5824",
            IsSpam = false,
            Messages = new List<ChatBubbleItem>
            {
                new() { SenderId = "julian", SenderName = "Julian Arceno", Initials = "JA", Content = "Sino yung panay sabi na itatakbo ko pera niyo kanina habang nangongolekta ako ng pambayad?", IsMine = false, TimeLabel = "Mon" }
            }
        },
        new ChatThreadItem
        {
            Id = "lovely-group",
            Title = "LovelyRose and Wayfriends",
            MembersHeader = "Lovely Rose, Tina, Prince",
            VehicleLabel = "4-Seater Grab",
            PartyCode = "LR8820",
            AvatarInitials = "LR",
            AvatarBg = "#D93848",
            IsSpam = false,
            Messages = new List<ChatBubbleItem>
            {
                new() { SenderId = "lovely", SenderName = "Lovely Rose", Initials = "LR", Content = "Talagang mapapadasal ka nalang like the angel u are 'pag may nakasabay kang ganyan!", IsMine = false, TimeLabel = "Sun" }
            }
        },
        new ChatThreadItem
        {
            Id = "promo-spam",
            Title = "Unknown Rider Invite",
            MembersHeader = "Unverified Request",
            VehicleLabel = "4-Seater Grab",
            PartyCode = "SPAM01",
            AvatarInitials = "UR",
            AvatarBg = "#7D6B5D",
            IsSpam = true,
            Messages = new List<ChatBubbleItem>
            {
                new() { SenderId = "unknown", SenderName = "Unknown", Initials = "?", Content = "Hey! Join our unverified ride promo link for free points.", IsMine = false, TimeLabel = "Last week" }
            }
        }
    };

    public Dictionary<string, WayfriendPublicProfile> Wayfriends { get; } = new(StringComparer.OrdinalIgnoreCase)
    {
        ["lovely"] = new WayfriendPublicProfile
        {
            Id = "lovely",
            FullName = "Lovely Rose",
            Handle = "@lovelyrose69",
            Bio = "single ready to mingle",
            Initials = "LR",
            AccountAge = "Account created 5 days ago",
            Zodiac = "Libra",
            Mbti = "INTJ",
            SchoolOrCompany = "University of Sto. Tomas",
            Location = "San Andres Bukid, Manila City, Philippines",
            Interests = new List<string> { "Cooking", "Baking", "Singing", "Drawing" },
            OverallRating = 5.9,
            Punctuality = 2.4,
            Attitude = 8.0,
            Responsiveness = 1.2,
            Moments = new List<MomentPost>
            {
                new() { Id = 1, AuthorHandle = "aiunatuazon", Content = "king bob so good so great and yess blahbolahblahblah", Likes = 18, Comments = 6, Shares = 2, AccentEmoji = "🍌" },
                new() { Id = 2, AuthorHandle = "aiunatuazon", Content = "ang ganda qouh ang pangit aangal may pigsa pwet", Likes = 18, Comments = 6, Shares = 2, AccentEmoji = "✨" }
            }
        },
        ["cathy"] = new WayfriendPublicProfile
        {
            Id = "cathy",
            FullName = "Cathy Fukiko",
            Handle = "@cathyfukiko",
            Bio = "Daily Sta. Mesa <-> Sampaloc commuter ☕",
            Initials = "CF",
            AccountAge = "Account created 3 months ago",
            Zodiac = "Virgo",
            Mbti = "INFJ",
            SchoolOrCompany = "Far Eastern University",
            Location = "Sampaloc, Manila, Philippines",
            Interests = new List<string> { "Matcha", "Lo-fi", "Reading", "Journaling" },
            OverallRating = 9.2,
            Punctuality = 9.5,
            Attitude = 9.4,
            Responsiveness = 8.7,
            Moments = new List<MomentPost>
            {
                new() { Id = 3, AuthorHandle = "cathyfukiko", Content = "Morning Grab share saved me ₱140 today! Smooth pickup near Anonas.", Likes = 24, Comments = 4, Shares = 1, AccentEmoji = "🚗" }
            }
        },
        ["malou"] = new WayfriendPublicProfile
        {
            Id = "malou",
            FullName = "Malou Wang",
            Handle = "@malouwang",
            Bio = "Always 5 mins early at the pickup pin.",
            Initials = "MW",
            AccountAge = "Account created 2 months ago",
            Zodiac = "Capricorn",
            Mbti = "ISTJ",
            SchoolOrCompany = "Polytechnic University of the Philippines",
            Location = "Pureza, Manila, Philippines",
            Interests = new List<string> { "Running", "Podcasts", "Cycling" },
            OverallRating = 8.8,
            Punctuality = 9.6,
            Attitude = 8.5,
            Responsiveness = 8.3,
            Moments = new List<MomentPost>
            {
                new() { Id = 4, AuthorHandle = "malouwang", Content = "6-seater group ride to PUP Main — split fare is super worth it!", Likes = 15, Comments = 2, Shares = 0, AccentEmoji = "⚡" }
            }
        },
        ["tina"] = new WayfriendPublicProfile
        {
            Id = "tina",
            FullName = "Tina Moorean",
            Handle = "@tinamoorean",
            Bio = "Playlist curator for morning traffic jams 🎧",
            Initials = "TM",
            AccountAge = "Account created 1 month ago",
            Zodiac = "Aquarius",
            Mbti = "ENTP",
            SchoolOrCompany = "University of the East",
            Location = "Pureza, Manila, Philippines",
            Interests = new List<string> { "Indie Pop", "Thrift", "Design", "Travel" },
            OverallRating = 8.5,
            Punctuality = 8.1,
            Attitude = 9.2,
            Responsiveness = 8.2,
            Moments = new List<MomentPost>()
        },
        ["bini"] = new WayfriendPublicProfile
        {
            Id = "bini",
            FullName = "Bini Lat",
            Handle = "@binilat",
            Bio = "Cherry on top commuter 🌸",
            Initials = "BL",
            AccountAge = "Account created 6 weeks ago",
            Zodiac = "Leo",
            Mbti = "ENFJ",
            SchoolOrCompany = "Polytechnic University of the Philippines",
            Location = "Sta. Mesa, Manila, Philippines",
            Interests = new List<string> { "Dance", "Coffee", "Karaoke" },
            OverallRating = 9.0,
            Punctuality = 8.9,
            Attitude = 9.5,
            Responsiveness = 8.6,
            Moments = new List<MomentPost>()
        },
        ["dina"] = new WayfriendPublicProfile
        {
            Id = "dina",
            FullName = "Dina Ligo",
            Handle = "@dinaligo",
            Bio = "Quiet rides & window seats please",
            Initials = "DL",
            AccountAge = "Account created 2 weeks ago",
            Zodiac = "Pisces",
            Mbti = "ISFP",
            SchoolOrCompany = "Centro Escolar University",
            Location = "Mendiola, Manila, Philippines",
            Interests = new List<string> { "Sketching", "Films", "Matcha" },
            OverallRating = 8.4,
            Punctuality = 8.0,
            Attitude = 8.9,
            Responsiveness = 8.3,
            Moments = new List<MomentPost>()
        }
    };

    public List<RideActivityItem> Activities { get; } = new()
    {
        new RideActivityItem
        {
            Id = 501,
            Title = "Anonas St → Sampaloc, Manila",
            VehicleLabel = "4-Seater Grab • Seat L2",
            DateLabel = "Today • 9:41 AM",
            Status = "Active Party",
            SplitAmount = 80m,
            PartyCode = "PXYNH2D12",
            BoardingPin = "4829",
            ThreadId = "jaxsjn12"
        },
        new RideActivityItem
        {
            Id = 502,
            Title = "Pureza LRT → PUP Main Gate",
            VehicleLabel = "6-Seater Grab • Seat R1",
            DateLabel = "Yesterday • 7:55 AM",
            Status = "Completed",
            SplitAmount = 65m,
            PartyCode = "MW9024",
            BoardingPin = "1904",
            ThreadId = "kian-group"
        },
        new RideActivityItem
        {
            Id = 503,
            Title = "UST España → Taft Ave",
            VehicleLabel = "4-Seater Grab • Seat M1",
            DateLabel = "Dec 09 • 5:30 PM",
            Status = "Completed",
            SplitAmount = 95m,
            PartyCode = "LR8820",
            BoardingPin = "7731",
            ThreadId = "lovely-group"
        }
    };

    public ConcurrentBag<string> SafetyReportsLog { get; } = new();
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
    public string? AvatarUrl { get; set; }
    public string Mbti { get; set; } = "";
    public string Zodiac { get; set; } = "";
    public string VerificationStatus { get; set; } = "Verified";
    public double TrustRating { get; set; } = 9.4;
    public List<string> Interests { get; set; } = new();
}

public class RidePartyItem
{
    public int Id { get; set; }
    public string HostId { get; set; } = "";
    public string HostName { get; set; } = "";
    public string HostInitials { get; set; } = "";
    public string HostMbti { get; set; } = "";
    public string Origin { get; set; } = "";
    public double OriginLat { get; set; } = 14.5995;
    public double OriginLng { get; set; } = 121.0114;
    public string Destination { get; set; } = "";
    public double DestLat { get; set; } = 14.6095;
    public double DestLng { get; set; } = 120.9917;
    public string VehicleLabel { get; set; } = "";
    public int SeaterTier { get; set; } = 4;
    public string DistanceLabel { get; set; } = "";
    public int DistanceMeters { get; set; }
    public string BadgeText { get; set; } = "UPCOMING";
    public bool IsUrgent { get; set; }
    public int SeatsAvailable { get; set; }
    public decimal EstimatedFare { get; set; }
    public decimal SplitFare { get; set; }
    public string DepartureLabel { get; set; } = "";
    public string PartyCode { get; set; } = "";
    public List<string> TakenSeats { get; set; } = new();
    public string Preference { get; set; } = "Anyone";
    public string Notes { get; set; } = "";
    public bool Joined { get; set; }
    public int MapX { get; set; }
    public int MapY { get; set; }
}

public class ActivePartyRoom
{
    public int Id { get; set; }
    public string Origin { get; set; } = "";
    public double OriginLat { get; set; } = 14.5995;
    public double OriginLng { get; set; } = 121.0114;
    public string Destination { get; set; } = "";
    public double DestLat { get; set; } = 14.6095;
    public double DestLng { get; set; } = 120.9917;
    public double DistanceKm { get; set; } = 2.6;
    public int EstimatedDurationMins { get; set; } = 10;
    public decimal EstimatedFare { get; set; } = 134m;
    public decimal SplitFare { get; set; } = 34m;
    public int SeaterTier { get; set; } = 4;
    public int MaxPassengers { get; set; } = 4;
    public string ChosenSeat { get; set; } = "L2";
    public string Passcode { get; set; } = "";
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
    public string Status { get; set; } = "Pending"; // Pending, Accepted, Rejected
}

public class ChatThreadItem
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public string MembersHeader { get; set; } = "";
    public string VehicleLabel { get; set; } = "";
    public string PartyCode { get; set; } = "";
    public string AvatarInitials { get; set; } = "";
    public string AvatarBg { get; set; } = "#823919";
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
