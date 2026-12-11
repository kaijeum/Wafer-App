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
        var tier = seaterTier == 6 ? 6 : 4;
        var cleanKm = Math.Max(0.2, Math.Round(roadDistanceKm, 2));
        var mins = durationMinutes.HasValue && durationMinutes.Value > 0
            ? Math.Max(4, (int)Math.Round(durationMinutes.Value))
            : EstimateDurationMinutes(cleanKm);

        // Calibrated to real Metro Manila GrabCar upfront pricing (~₱280 for ~6.2 km)
        decimal baseFare = tier == 6 ? 85m : 70m;
        decimal perKm = tier == 6 ? 26m : 22m;
        decimal perMin = tier == 6 ? 3.0m : 2.5m;
        decimal bookingFee = 20m; // Platform + booking fee
        decimal minimumFare = tier == 6 ? 135m : 110m;

        var distanceFee = Math.Round((decimal)cleanKm * perKm, 0);
        var timeFee = Math.Round(mins * perMin, 0);
        var rawTotal = baseFare + distanceFee + timeFee + bookingFee;
        var total = Math.Max(minimumFare, Math.Round(rawTotal, 0));
        var peakHigh = Math.Round(total * 1.18m, 0);

        var splitCount = Math.Clamp(splitWays ?? tier, 1, tier);
        var splitFare = Math.Ceiling(total / splitCount);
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
            SoloSavings: savings,
            SplitSeats: splitCount,
            RecommendedRadiusKm: recommendedRadius);
    }

    private static double ToRadians(double deg) => deg * (Math.PI / 180.0);
}
