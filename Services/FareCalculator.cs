namespace Wafer.Services;

public sealed record GrabFareEstimate(
    int SeaterTier,
    double DistanceKm,
    int DurationMinutes,
    decimal BaseFare,
    decimal DistanceFee,
    decimal TimeFee,
    decimal BookingFee,
    decimal EstimatedTotal,
    decimal PeakHighTotal,
    decimal SplitFare,
    decimal SplitFareHigh,
    decimal SoloSavings,
    int SplitSeats,
    double RecommendedRadiusKm);

public static class FareCalculator
{
    public const double EarthRadiusKm = 6371.0;

    public static double CalculateHaversineKm(double lat1, double lon1, double lat2, double lon2)
    {
        var dLat = ToRadians(lat2 - lat1);
        var dLon = ToRadians(lon2 - lon1);
        var a = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) +
                Math.Cos(ToRadians(lat1)) * Math.Cos(ToRadians(lat2)) *
                Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
        var c = 2 * Math.Atan2(Math.Sqrt(a), Math.Sqrt(1 - a));
        return EarthRadiusKm * c;
    }

    public static double EstimateRoadDistanceKm(double straightLineKm)
    {
        if (straightLineKm <= 0.05) return 0.2;
        return Math.Round(straightLineKm * 1.26, 2);
    }

    public static int EstimateDurationMinutes(double roadDistanceKm)
    {
        if (roadDistanceKm <= 0.1) return 4;
        // Metro Manila daytime urban average ~18 km/h + 2 min pickup buffer
        return Math.Max(4, (int)Math.Round((roadDistanceKm / 18.0) * 60.0 + 2));
    }

    /// <summary>
    /// Default search radius is 1.5km - 2.0km for local trips, and scales higher
    /// proportionally as the pickup-to-destination distance increases.
    /// </summary>
    public static double CalculateDefaultRadiusKm(double tripDistanceKm)
    {
        if (tripDistanceKm <= 1.5) return 1.5;
        if (tripDistanceKm <= 5.0)
        {
            var scaled = 1.5 + ((tripDistanceKm - 1.5) / 3.5) * 0.5;
            return Math.Round(scaled, 1);
        }

        var extended = 2.0 + (tripDistanceKm - 5.0) * 0.25;
        return Math.Round(Math.Min(12.0, extended), 1);
    }

    public static GrabFareEstimate CalculateGrabFare(
        double roadDistanceKm,
        double? durationMinutes,
        int seaterTier,
        int? splitWays = null)
    {
        var isPremium = seaterTier == 8;
        var tier = isPremium ? 4 : (seaterTier == 6 ? 6 : 4);
        var cleanKm = Math.Max(0.2, Math.Round(roadDistanceKm, 2));
        var mins = durationMinutes.HasValue && durationMinutes.Value > 0
            ? Math.Max(4, (int)Math.Round(durationMinutes.Value))
            : EstimateDurationMinutes(cleanKm);

        // 2026 Philippines GrabCar Reference Rates (calculators.ph):
        // GrabCar (4-seater): ₱65 base, ₱15/km, ₱2/min
        // GrabCar (6-seater): ₱75 base, ₱18/km, ₱2/min
        // GrabCar Premium:    ₱165 base, ₱22/km, ₱2.50/min
        decimal baseFare = isPremium ? 165m : (tier == 6 ? 75m : 65m);
        decimal perKm = isPremium ? 22m : (tier == 6 ? 18m : 15m);
        decimal perMin = isPremium ? 2.5m : 2.0m;
        decimal bookingFee = 0m;
        decimal minimumFare = isPremium ? 185m : (tier == 6 ? 95m : 80m);

        var distanceFee = Math.Round((decimal)cleanKm * perKm, 0);
        var timeFee = Math.Round(mins * perMin, 0);
        var rawTotal = baseFare + distanceFee + timeFee + bookingFee;
        var total = Math.Max(minimumFare, Math.Round(rawTotal, 0));
        var peakHigh = Math.Round(total * 1.25m, 0);

        var splitCount = Math.Clamp(splitWays ?? tier, 1, tier);
        var splitFare = Math.Ceiling(total / splitCount);
        var splitFareHigh = Math.Ceiling(peakHigh / splitCount);
        var savings = Math.Max(0m, total - splitFare);
        var recommendedRadius = CalculateDefaultRadiusKm(cleanKm);

        return new GrabFareEstimate(
            SeaterTier: tier,
            DistanceKm: cleanKm,
            DurationMinutes: mins,
            BaseFare: baseFare,
            DistanceFee: distanceFee,
            TimeFee: timeFee,
            BookingFee: bookingFee,
            EstimatedTotal: total,
            PeakHighTotal: peakHigh,
            SplitFare: splitFare,
            SplitFareHigh: splitFareHigh,
            SoloSavings: savings,
            SplitSeats: splitCount,
            RecommendedRadiusKm: recommendedRadius);
    }

    /// <summary>
    /// Computes a 0-100 route compatibility score combining pickup proximity,
    /// destination proximity, and travel-direction alignment (cosine similarity).
    /// </summary>
    public static int CalculateRouteMatchScore(
        double userPickupLat, double userPickupLon,
        double userDestLat, double userDestLon,
        double partyOriginLat, double partyOriginLon,
        double partyDestLat, double partyDestLon,
        double searchRadiusKm)
    {
        var pickupDist = CalculateHaversineKm(userPickupLat, userPickupLon, partyOriginLat, partyOriginLon);
        var destDist = CalculateHaversineKm(userDestLat, userDestLon, partyDestLat, partyDestLon);

        // Pickup score (0..45): closer to user pickup = higher score
        var radius = Math.Max(0.5, searchRadiusKm);
        var pickupScore = Math.Max(0.0, 45.0 * (1.0 - (pickupDist / (radius * 1.4))));

        // Destination proximity score (0..35)
        var destScore = Math.Max(0.0, 35.0 * (1.0 - (destDist / 8.0)));

        // Direction vector cosine similarity (0..20)
        var uDx = userDestLon - userPickupLon;
        var uDy = userDestLat - userPickupLat;
        var pDx = partyDestLon - partyOriginLon;
        var pDy = partyDestLat - partyOriginLat;
        var uMag = Math.Sqrt(uDx * uDx + uDy * uDy);
        var pMag = Math.Sqrt(pDx * pDx + pDy * pDy);

        double dirScore = 10.0;
        if (uMag > 1e-5 && pMag > 1e-5)
        {
            var cos = ((uDx * pDx) + (uDy * pDy)) / (uMag * pMag);
            dirScore = Math.Max(0.0, (cos + 1.0) * 10.0); // maps [-1, 1] -> [0, 20]
        }

        return Math.Clamp((int)Math.Round(pickupScore + destScore + dirScore), 5, 99);
    }

    private static double ToRadians(double deg) => deg * (Math.PI / 180.0);
}
