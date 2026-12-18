using System.Globalization;

namespace Wafer.Services;

/// <summary>
/// Centralized timezone, departure parsing/formatting, proximity ETA calculation,
/// and ride lifecycle status mapping so values stay consistent across devices and servers.
/// </summary>
public static class WayferTimeHelper
{
    private static readonly TimeZoneInfo ManilaTimeZone = ResolveManilaTimeZone();

    private static TimeZoneInfo ResolveManilaTimeZone()
    {
        foreach (var id in new[] { "Asia/Manila", "Singapore Standard Time" })
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(id);
            }
            catch
            {
                // Try next ID
            }
        }
        return TimeZoneInfo.CreateCustomTimeZone("PHST", TimeSpan.FromHours(8), "Philippine Standard Time", "PHT");
    }

    public static DateTime EnsureUtc(DateTime dt)
    {
        return dt.Kind switch
        {
            DateTimeKind.Utc => dt,
            DateTimeKind.Local => dt.ToUniversalTime(),
            _ => DateTime.SpecifyKind(dt, DateTimeKind.Utc)
        };
    }

    public static string ToIsoUtc(DateTime dt)
    {
        return EnsureUtc(dt).ToString("O", CultureInfo.InvariantCulture);
    }

    public static DateTime ToManilaTime(DateTime utcOrUnspecified)
    {
        var utc = EnsureUtc(utcOrUnspecified);
        return TimeZoneInfo.ConvertTimeFromUtc(utc, ManilaTimeZone);
    }

    public static string FormatShortTime(DateTime utcOrUnspecified)
    {
        return ToManilaTime(utcOrUnspecified).ToString("h:mm tt", CultureInfo.InvariantCulture);
    }

    public static string FormatDateAndTime(DateTime utcOrUnspecified)
    {
        return ToManilaTime(utcOrUnspecified).ToString("MMM d • h:mm tt", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Parses a client-submitted scheduled departure time accurately into UTC regardless of server OS timezone.
    /// Prefers ISO-8601 UTC string from client JS (`new Date(val).toISOString()`), then falls back to
    /// client timezone offset minutes (`Date.getTimezoneOffset()`), then Philippine Standard Time (UTC+8).
    /// </summary>
    public static (bool IsValid, DateTime UtcTime, string? ErrorMessage) TryParseScheduledDepartureUtc(
        string? scheduledDepartureIso,
        DateTime? scheduledDepartureLocal,
        int? clientTzOffsetMinutes)
    {
        DateTime parsedUtc;

        if (!string.IsNullOrWhiteSpace(scheduledDepartureIso) &&
            DateTimeOffset.TryParse(scheduledDepartureIso.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var dto))
        {
            parsedUtc = dto.UtcDateTime;
        }
        else if (scheduledDepartureLocal.HasValue)
        {
            var raw = DateTime.SpecifyKind(scheduledDepartureLocal.Value, DateTimeKind.Unspecified);
            if (clientTzOffsetMinutes.HasValue && clientTzOffsetMinutes.Value is >= -840 and <= 840)
            {
                // JS Date.getTimezoneOffset() returns (UTC - Local) in minutes (e.g., -480 for UTC+8)
                parsedUtc = DateTime.SpecifyKind(raw.AddMinutes(clientTzOffsetMinutes.Value), DateTimeKind.Utc);
            }
            else
            {
                parsedUtc = TimeZoneInfo.ConvertTimeToUtc(raw, ManilaTimeZone);
            }
        }
        else
        {
            return (false, DateTime.UtcNow, "Please select a valid departure date and time.");
        }

        if (parsedUtc < DateTime.UtcNow.AddMinutes(-1))
        {
            return (false, parsedUtc, "Scheduled departure time cannot be in the past.");
        }

        if (parsedUtc > DateTime.UtcNow.AddDays(30))
        {
            return (false, parsedUtc, "Scheduled departure time must be within the next 30 days.");
        }

        return (true, parsedUtc, null);
    }

    public static string FormatDepartureLabel(DateTime departureTimeUtc, string? bookingUrgency, string? status = null)
    {
        if (string.Equals(status, "Completed", StringComparison.OrdinalIgnoreCase))
            return "Completed";
        if (string.Equals(status, "Boarded", StringComparison.OrdinalIgnoreCase))
            return "All boarded";
        if (string.Equals(status, "Cancelled", StringComparison.OrdinalIgnoreCase))
            return "Cancelled";
        if (string.Equals(status, "Expired", StringComparison.OrdinalIgnoreCase))
            return "Expired";

        var utc = EnsureUtc(departureTimeUtc);
        var diffMins = (utc - DateTime.UtcNow).TotalMinutes;
        var isUpcoming = string.Equals(bookingUrgency, "Upcoming", StringComparison.OrdinalIgnoreCase);

        if (isUpcoming)
        {
            var formatted = FormatDateAndTime(utc);
            if (diffMins <= -5) return $"{formatted} (Grace ended)";
            if (diffMins <= 0) return $"{formatted} (Departing now)";
            if (diffMins <= 60) return $"{formatted} (in {Math.Max(1, (int)Math.Round(diffMins))}m)";
            return formatted;
        }

        if (diffMins <= 0.5)
            return "Leaving now";
        var mins = Math.Max(1, (int)Math.Round(diffMins));
        if (mins <= 60)
            return $"In {mins} min{(mins == 1 ? "" : "s")}";

        return FormatDateAndTime(utc);
    }

    /// <summary>
    /// Calculates non-negative proximity ETA in minutes from the user's pickup coordinates to a party's pickup hub.
    /// Uses 1.25x urban street-grid detour factor, 4.5 km/h walking speed up to 1.5 km, and 18 km/h short-transit approach beyond 1.5 km.
    /// </summary>
    public static (int Minutes, string Label) CalculateProximity(double straightDistanceKm, bool isHost = false)
    {
        if (isHost) return (0, "At your pickup pin");

        var cleanKm = Math.Max(0.0, double.IsFinite(straightDistanceKm) ? straightDistanceKm : 0.0);
        if (cleanKm < 0.04)
            return (0, "At pickup hub (<1 min)");

        var streetKm = cleanKm * 1.25;
        if (streetKm <= 1.5)
        {
            var walkMins = Math.Max(1, (int)Math.Round((streetKm / 4.5) * 60.0));
            return (walkMins, $"~{walkMins} min walk");
        }

        var approachMins = Math.Max(2, (int)Math.Round((streetKm / 18.0) * 60.0 + 1.0));
        return (approachMins, $"~{approachMins} min away");
    }

    /// <summary>
    /// Maps internal RideSession.Status to the user-facing 5-stage ride flow:
    /// 0: Searching -> 1: Matched -> 2: Booking Confirmed -> 3: Boarded -> 4: Completed
    /// </summary>
    public static (string DisplayLabel, int StageIndex) MapRideStage(string? rawStatus, int occupiedSeats = 1, int seaterTier = 4)
    {
        var s = (rawStatus ?? "Open").Trim();
        if (string.Equals(s, "Completed", StringComparison.OrdinalIgnoreCase))
            return ("Completed", 4);
        if (string.Equals(s, "Boarded", StringComparison.OrdinalIgnoreCase))
            return ("Boarded", 3);
        if (string.Equals(s, "BookingConfirmed", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(s, "Booking Confirmed", StringComparison.OrdinalIgnoreCase))
            return ("Booking Confirmed", 2);
        if (string.Equals(s, "Matched", StringComparison.OrdinalIgnoreCase) || occupiedSeats >= seaterTier)
            return ("Matched", 1);
        if (string.Equals(s, "Cancelled", StringComparison.OrdinalIgnoreCase))
            return ("Cancelled", -1);
        if (string.Equals(s, "Expired", StringComparison.OrdinalIgnoreCase))
            return ("Expired", -1);

        return ("Searching", 0);
    }
}
