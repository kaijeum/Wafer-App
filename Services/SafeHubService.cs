namespace Wafer.Services;

/// <summary>Safety tier of a curated meeting hub. Lower value = safer / higher priority.</summary>
public enum SafeHubTier
{
    TransitStation = 1,
    MallOrTerminal = 2,
    UniversityOrLandmark = 3
}

/// <summary>A verified, well-lit, high-foot-traffic public meeting point.</summary>
public sealed record SafeHub(string Name, string Category, SafeHubTier Tier, double Latitude, double Longitude)
{
    public string TierLabel => Tier switch
    {
        SafeHubTier.TransitStation => "Transit station",
        SafeHubTier.MallOrTerminal => "Mall / terminal",
        _ => "University / landmark"
    };
}

/// <summary>Result of a "conflicting drop-offs" suggestion.</summary>
public sealed record SafeHubSuggestion(
    SafeHub Hub,
    double ConflictMeters,
    double WalkFromRoomDropoffMeters,
    double WalkFromUserPinMeters,
    double MidpointLatitude,
    double MidpointLongitude);

/// <summary>
/// Haversine distance helpers plus a curated Metro Manila safe-hub directory.
/// Hubs are only ever picked from the curated list; arbitrary coordinates
/// (alleys, residential streets, unknown spots) are never suggested.
/// </summary>
public sealed class SafeHubService
{
    public const double DefaultRadiusKm = 1.0;

    /// <summary>Drop-offs closer than this are treated as "the same stop".</summary>
    public const double SameStopMeters = 100;

    /// <summary>A suggested hub must be within this walk of BOTH drop-off pins.</summary>
    public const double MaxWalkMeters = 1000;

    // Added to a hub's distance score so higher-safety tiers win unless a lower
    // tier is meaningfully closer to the midpoint.
    private static double TierPenaltyMeters(SafeHubTier tier) => tier switch
    {
        SafeHubTier.TransitStation => 0,
        SafeHubTier.MallOrTerminal => 150,
        _ => 300
    };

    private const double EarthRadiusMeters = 6_371_000;

    // Coordinates are approximate station / gate locations. Have the team verify
    // them against the map before launch.
    private static readonly IReadOnlyList<SafeHub> Hubs = new List<SafeHub>
    {
        // Tier 1: LRT-1
        new("LRT-1 Roosevelt Station", "LRT-1", SafeHubTier.TransitStation, 14.6573, 121.0214),
        new("LRT-1 Balintawak Station", "LRT-1", SafeHubTier.TransitStation, 14.6577, 121.0036),
        new("LRT-1 Monumento Station", "LRT-1", SafeHubTier.TransitStation, 14.6543, 120.9839),
        new("LRT-1 Doroteo Jose Station", "LRT-1", SafeHubTier.TransitStation, 14.6055, 120.9822),
        new("LRT-1 Carriedo Station", "LRT-1", SafeHubTier.TransitStation, 14.5991, 120.9813),
        new("LRT-1 UN Avenue Station", "LRT-1", SafeHubTier.TransitStation, 14.5826, 120.9847),
        new("LRT-1 Pedro Gil Station", "LRT-1", SafeHubTier.TransitStation, 14.5766, 120.9880),
        new("LRT-1 Quirino Station", "LRT-1", SafeHubTier.TransitStation, 14.5703, 120.9916),
        new("LRT-1 Vito Cruz Station", "LRT-1", SafeHubTier.TransitStation, 14.5633, 120.9948),
        new("LRT-1 Gil Puyat Station", "LRT-1", SafeHubTier.TransitStation, 14.5542, 120.9971),
        new("LRT-1 Libertad Station", "LRT-1", SafeHubTier.TransitStation, 14.5477, 120.9986),
        new("LRT-1 EDSA Station", "LRT-1", SafeHubTier.TransitStation, 14.5388, 121.0006),
        new("LRT-1 Baclaran Station", "LRT-1", SafeHubTier.TransitStation, 14.5340, 120.9983),

        // Tier 1: LRT-2
        new("LRT-2 Recto Station", "LRT-2", SafeHubTier.TransitStation, 14.6036, 120.9835),
        new("LRT-2 Legarda Station", "LRT-2", SafeHubTier.TransitStation, 14.6006, 120.9922),
        new("LRT-2 Pureza Station", "LRT-2", SafeHubTier.TransitStation, 14.6016, 121.0053),
        new("LRT-2 V. Mapa Station", "LRT-2", SafeHubTier.TransitStation, 14.6040, 121.0173),
        new("LRT-2 J. Ruiz Station", "LRT-2", SafeHubTier.TransitStation, 14.6104, 121.0261),
        new("LRT-2 Gilmore Station", "LRT-2", SafeHubTier.TransitStation, 14.6133, 121.0342),
        new("LRT-2 Betty Go-Belmonte Station", "LRT-2", SafeHubTier.TransitStation, 14.6184, 121.0426),
        new("LRT-2 Cubao Station", "LRT-2", SafeHubTier.TransitStation, 14.6226, 121.0526),
        new("LRT-2 Anonas Station", "LRT-2", SafeHubTier.TransitStation, 14.6280, 121.0647),
        new("LRT-2 Katipunan Station", "LRT-2", SafeHubTier.TransitStation, 14.6311, 121.0728),
        new("LRT-2 Santolan Station", "LRT-2", SafeHubTier.TransitStation, 14.6224, 121.0861),

        // Tier 1: MRT-3
        new("MRT-3 North Avenue Station", "MRT-3", SafeHubTier.TransitStation, 14.6521, 121.0323),
        new("MRT-3 Quezon Avenue Station", "MRT-3", SafeHubTier.TransitStation, 14.6428, 121.0385),
        new("MRT-3 GMA-Kamuning Station", "MRT-3", SafeHubTier.TransitStation, 14.6353, 121.0432),
        new("MRT-3 Cubao Station", "MRT-3", SafeHubTier.TransitStation, 14.6194, 121.0510),
        new("MRT-3 Santolan-Annapolis Station", "MRT-3", SafeHubTier.TransitStation, 14.6081, 121.0561),
        new("MRT-3 Ortigas Station", "MRT-3", SafeHubTier.TransitStation, 14.5878, 121.0566),
        new("MRT-3 Shaw Boulevard Station", "MRT-3", SafeHubTier.TransitStation, 14.5812, 121.0536),
        new("MRT-3 Boni Station", "MRT-3", SafeHubTier.TransitStation, 14.5740, 121.0480),
        new("MRT-3 Guadalupe Station", "MRT-3", SafeHubTier.TransitStation, 14.5671, 121.0455),
        new("MRT-3 Buendia Station", "MRT-3", SafeHubTier.TransitStation, 14.5539, 121.0345),
        new("MRT-3 Ayala Station", "MRT-3", SafeHubTier.TransitStation, 14.5490, 121.0276),
        new("MRT-3 Magallanes Station", "MRT-3", SafeHubTier.TransitStation, 14.5420, 121.0197),
        new("MRT-3 Taft Avenue Station", "MRT-3", SafeHubTier.TransitStation, 14.5376, 121.0010),

        // Tier 2: major malls and transport terminals
        new("SM City Sta. Mesa", "Mall", SafeHubTier.MallOrTerminal, 14.6046, 121.0171),
        new("Gateway Mall", "Mall", SafeHubTier.MallOrTerminal, 14.6208, 121.0530),
        new("SM Megamall", "Mall", SafeHubTier.MallOrTerminal, 14.5850, 121.0565),
        new("Trinoma", "Mall", SafeHubTier.MallOrTerminal, 14.6537, 121.0331),
        new("SM City North EDSA", "Mall", SafeHubTier.MallOrTerminal, 14.6563, 121.0300),
        new("Robinsons Place Manila", "Mall", SafeHubTier.MallOrTerminal, 14.5766, 120.9859),
        new("PITX (Parañaque Integrated Terminal Exchange)", "Terminal", SafeHubTier.MallOrTerminal, 14.5084, 120.9915),
        new("One Ayala", "Terminal", SafeHubTier.MallOrTerminal, 14.5486, 121.0272),
        new("Greenbelt, Makati", "Mall", SafeHubTier.MallOrTerminal, 14.5527, 121.0211),
        new("SM Mall of Asia", "Mall", SafeHubTier.MallOrTerminal, 14.5352, 120.9822),

        // Tier 3: well-lit universities and major landmarks
        new("PUP Sta. Mesa Main Gate", "University", SafeHubTier.UniversityOrLandmark, 14.5977, 121.0107),
        new("UST España Gate", "University", SafeHubTier.UniversityOrLandmark, 14.6099, 120.9896),
        new("UP Diliman (Quezon Hall)", "University", SafeHubTier.UniversityOrLandmark, 14.6537, 121.0685),
        new("FEU Morayta", "University", SafeHubTier.UniversityOrLandmark, 14.6040, 120.9877),
        new("Ateneo de Manila Katipunan Gate", "University", SafeHubTier.UniversityOrLandmark, 14.6395, 121.0780),
        new("De La Salle University Taft", "University", SafeHubTier.UniversityOrLandmark, 14.5649, 120.9932),
        new("University of the East Recto", "University", SafeHubTier.UniversityOrLandmark, 14.6019, 120.9890),
    };

    public IReadOnlyList<SafeHub> AllHubs => Hubs;

    // ---------------------------------------------------------------
    // Distance helpers
    // ---------------------------------------------------------------

    /// <summary>Great-circle distance in meters (Haversine).</summary>
    public static double DistanceMeters(double lat1, double lng1, double lat2, double lng2)
    {
        var dLat = ToRadians(lat2 - lat1);
        var dLng = ToRadians(lng2 - lng1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(ToRadians(lat1)) * Math.Cos(ToRadians(lat2)) *
                Math.Sin(dLng / 2) * Math.Sin(dLng / 2);
        return EarthRadiusMeters * 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
    }

    public static double DistanceKm(double lat1, double lng1, double lat2, double lng2)
        => DistanceMeters(lat1, lng1, lat2, lng2) / 1000d;

    public static bool IsWithinRadius(double lat1, double lng1, double lat2, double lng2, double radiusKm = DefaultRadiusKm)
        => DistanceKm(lat1, lng1, lat2, lng2) <= radiusKm;

    /// <summary>
    /// Cheap lat/lng bounding box used to pre-filter rows in SQL before the
    /// exact Haversine check runs in memory.
    /// </summary>
    public static (double MinLat, double MaxLat, double MinLng, double MaxLng) BoundingBox(double lat, double lng, double radiusKm)
    {
        var dLat = radiusKm / 111.32;
        var dLng = radiusKm / (111.32 * Math.Max(Math.Cos(ToRadians(lat)), 0.01));
        return (lat - dLat, lat + dLat, lng - dLng, lng + dLng);
    }

    public static (double Latitude, double Longitude) Midpoint(double lat1, double lng1, double lat2, double lng2)
    {
        var phi1 = ToRadians(lat1);
        var phi2 = ToRadians(lat2);
        var lambda1 = ToRadians(lng1);
        var dLambda = ToRadians(lng2 - lng1);

        var bx = Math.Cos(phi2) * Math.Cos(dLambda);
        var by = Math.Cos(phi2) * Math.Sin(dLambda);
        var phi3 = Math.Atan2(Math.Sin(phi1) + Math.Sin(phi2),
            Math.Sqrt((Math.Cos(phi1) + bx) * (Math.Cos(phi1) + bx) + by * by));
        var lambda3 = lambda1 + Math.Atan2(by, Math.Cos(phi1) + bx);
        return (ToDegrees(phi3), ToDegrees(lambda3));
    }

    // ---------------------------------------------------------------
    // Safe hub matching
    // ---------------------------------------------------------------

    /// <summary>
    /// For two drop-off pins that differ but sit within 1 km, returns the best
    /// curated hub near their midpoint. Returns null when the pins are the same
    /// stop, farther than 1 km apart, or no safe hub is within a walkable
    /// distance of both pins.
    /// </summary>
    public SafeHubSuggestion? SuggestCentralLandmark(
        double roomDropLat, double roomDropLng,
        double userDropLat, double userDropLng)
    {
        var conflict = DistanceMeters(roomDropLat, roomDropLng, userDropLat, userDropLng);
        if (conflict < SameStopMeters || conflict > DefaultRadiusKm * 1000)
        {
            return null;
        }

        var (midLat, midLng) = Midpoint(roomDropLat, roomDropLng, userDropLat, userDropLng);

        SafeHub? best = null;
        var bestScore = double.MaxValue;
        double bestRoomWalk = 0, bestUserWalk = 0;

        foreach (var hub in Hubs)
        {
            var roomWalk = DistanceMeters(roomDropLat, roomDropLng, hub.Latitude, hub.Longitude);
            var userWalk = DistanceMeters(userDropLat, userDropLng, hub.Latitude, hub.Longitude);
            if (roomWalk > MaxWalkMeters || userWalk > MaxWalkMeters)
            {
                continue;
            }

            var score = DistanceMeters(midLat, midLng, hub.Latitude, hub.Longitude) + TierPenaltyMeters(hub.Tier);
            if (score < bestScore)
            {
                best = hub;
                bestScore = score;
                bestRoomWalk = roomWalk;
                bestUserWalk = userWalk;
            }
        }

        return best is null
            ? null
            : new SafeHubSuggestion(best, conflict, bestRoomWalk, bestUserWalk, midLat, midLng);
    }

    /// <summary>
    /// Nearest curated hub to a single point (tier-weighted), within
    /// <paramref name="maxMeters"/>. Used when there is no conflicting pin.
    /// </summary>
    public (SafeHub Hub, double Meters)? NearestSafeHub(double lat, double lng, double maxMeters = MaxWalkMeters)
    {
        SafeHub? best = null;
        var bestScore = double.MaxValue;
        double bestDistance = 0;

        foreach (var hub in Hubs)
        {
            var d = DistanceMeters(lat, lng, hub.Latitude, hub.Longitude);
            if (d > maxMeters)
            {
                continue;
            }

            var score = d + TierPenaltyMeters(hub.Tier);
            if (score < bestScore)
            {
                best = hub;
                bestScore = score;
                bestDistance = d;
            }
        }

        return best is null ? null : (best, bestDistance);
    }

    private static double ToRadians(double degrees) => degrees * Math.PI / 180d;
    private static double ToDegrees(double radians) => radians * 180d / Math.PI;
}
