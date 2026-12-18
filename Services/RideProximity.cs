using System.Collections.Concurrent;
using Wafer.Models;

namespace Wafer.Services;

/// <summary>
/// Shared proximity / ETA maths for the Scheduled Departure &amp; Proximity Timer feature.
/// Walking speed is a fixed default (80 m/min, about 4.8 km/h) so no paid routing API is needed.
/// </summary>
public static class RideProximity
{
    public const double WalkMetersPerMinute = 80.0;
    public const double ArrivedMeters = 50.0;

    /// <summary>
    /// The host has no <see cref="MatchParticipant"/> row, so their live crumb is kept in memory only
    /// (no schema change). Key = ride session id.
    /// </summary>
    public static readonly ConcurrentDictionary<int, (double Lat, double Lng)> HostCrumbs = new();

    public sealed record Snapshot(
        double? Lat,
        double? Lng,
        bool HasLiveLocation,
        int DistanceMeters,
        int EtaMinutes,
        int EtaSeconds,
        bool Arrived);

    public static double HaversineMeters(double lat1, double lon1, double lat2, double lon2)
        => FareCalculator.CalculateHaversineKm(lat1, lon1, lat2, lon2) * 1000.0;

    /// <summary>Distance and walking ETA from a rider's best-known position to the meeting hub.</summary>
    public static Snapshot Compute(double? crumbLat, double? crumbLng, double fallbackLat, double fallbackLng, double hubLat, double hubLng)
    {
        var live = crumbLat.HasValue && crumbLng.HasValue;
        var lat = live ? crumbLat!.Value : fallbackLat;
        var lng = live ? crumbLng!.Value : fallbackLng;

        var meters = HaversineMeters(lat, lng, hubLat, hubLng);
        var arrived = meters <= ArrivedMeters;
        var etaSeconds = arrived ? 0 : (int)Math.Round(meters / WalkMetersPerMinute * 60.0);
        var etaMinutes = arrived ? 0 : (int)Math.Ceiling(meters / WalkMetersPerMinute);

        return new Snapshot(lat, lng, live, (int)Math.Round(meters), etaMinutes, etaSeconds, arrived);
    }

    public static Snapshot ForParticipant(MatchParticipant p, RideSession session)
        => Compute(p.CurrentCrumbLat, p.CurrentCrumbLng,
            p.PassengerUser?.PickupLat ?? session.PickupLatitude,
            p.PassengerUser?.PickupLng ?? session.PickupLongitude,
            session.PickupLatitude, session.PickupLongitude);

    public static Snapshot ForHost(RideSession session)
    {
        double? lat = null, lng = null;
        if (HostCrumbs.TryGetValue(session.Id, out var c)) { lat = c.Lat; lng = c.Lng; }
        return Compute(lat, lng,
            session.HostUser?.PickupLat ?? session.PickupLatitude,
            session.HostUser?.PickupLng ?? session.PickupLongitude,
            session.PickupLatitude, session.PickupLongitude);
    }

    /// <summary>UTC-tagged ISO-8601 string the browser can parse unambiguously.</summary>
    public static string ToUtcIso(DateTime dt)
        => DateTime.SpecifyKind(dt, dt.Kind == DateTimeKind.Local ? DateTimeKind.Local : DateTimeKind.Utc)
            .ToUniversalTime().ToString("O");
}
