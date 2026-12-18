using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace Wafer.Services;

public sealed class GoogleMapsOptions
{
    public const string SectionName = "GoogleMaps";

    /// <summary>
    /// Browser Maps JavaScript API key. Configure via User Secrets (`dotnet user-secrets set "GoogleMaps:ApiKey" "..."`)
    /// or Environment Variable (`GoogleMaps__ApiKey` / `GOOGLE_MAPS_API_KEY`). Never hardcode in appsettings.json.
    /// In Google Cloud Console, restrict this key by HTTP Referrers for your authorized origins
    /// (e.g., https://your-app.azurewebsites.net/*, https://*.devtunnels.ms/*, http://localhost:5278/*, https://localhost:7289/*)
    /// and restrict APIs to: Maps JavaScript API, Places API, Geocoding API, Directions API.
    /// </summary>
    public string ApiKey { get; set; } = string.Empty;

    /// <summary>
    /// Optional separate server-side API key (IP-restricted in Google Cloud Console) for backend geocoding/directions proxy.
    /// </summary>
    public string ServerApiKey { get; set; } = string.Empty;

    /// <summary>
    /// Optional Google Cloud Map ID for vector map styling.
    /// </summary>
    public string MapId { get; set; } = string.Empty;

    /// <summary>
    /// Optional comma-separated list of expected HTTP referrer hosts for environment diagnostics.
    /// </summary>
    public string AllowedReferrerHosts { get; set; } = string.Empty;

    /// <summary>
    /// Enables resilient interactive fallback map if Google Maps fails to load due to missing key, billing, or referrer block.
    /// </summary>
    public bool EnableResilientFallback { get; set; } = true;
}

public sealed record ClientMapsRuntimeConfig(
    bool HasGoogleApiKey,
    string? BrowserApiKey,
    string? MapId,
    bool IsHostInConfiguredReferrers,
    bool EnableFallback,
    string EnvironmentName,
    string CurrentOrigin,
    string? DiagnosticNotice);

public sealed class GoogleMapsService
{
    private readonly IConfiguration _config;
    private readonly IHostEnvironment _env;

    public GoogleMapsService(IConfiguration config, IHostEnvironment env)
    {
        _config = config;
        _env = env;
    }

    public GoogleMapsOptions GetOptions()
    {
        var opts = new GoogleMapsOptions();
        _config.GetSection(GoogleMapsOptions.SectionName).Bind(opts);

        if (string.IsNullOrWhiteSpace(opts.ApiKey))
        {
            opts.ApiKey = (_config["GOOGLE_MAPS_API_KEY"] ?? string.Empty).Trim();
        }
        else
        {
            opts.ApiKey = opts.ApiKey.Trim();
        }

        if (string.IsNullOrWhiteSpace(opts.ServerApiKey))
        {
            opts.ServerApiKey = (_config["GOOGLE_MAPS_SERVER_API_KEY"] ?? string.Empty).Trim();
        }
        else
        {
            opts.ServerApiKey = opts.ServerApiKey.Trim();
        }

        // Ignore placeholder values accidentally pasted into config
        if (IsPlaceholder(opts.ApiKey)) opts.ApiKey = string.Empty;
        if (IsPlaceholder(opts.ServerApiKey)) opts.ServerApiKey = string.Empty;

        return opts;
    }

    public string? GetServerGeocodingKey()
    {
        var opts = GetOptions();
        if (!string.IsNullOrWhiteSpace(opts.ServerApiKey)) return opts.ServerApiKey;
        if (!string.IsNullOrWhiteSpace(opts.ApiKey)) return opts.ApiKey;
        return null;
    }

    public ClientMapsRuntimeConfig GetClientConfig(HttpContext? httpContext)
    {
        var opts = GetOptions();
        var req = httpContext?.Request;
        var host = req?.Host.Host ?? "localhost";
        var origin = req != null ? $"{req.Scheme}://{req.Host}" : "http://localhost";
        var hasKey = !string.IsNullOrWhiteSpace(opts.ApiKey);

        var allowedHosts = (opts.AllowedReferrerHosts ?? string.Empty)
            .Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var hostAllowed = allowedHosts.Length == 0 || allowedHosts.Any(pattern => HostMatches(host, pattern));

        string? notice = null;
        if (!hasKey)
        {
            notice = "Google Maps API key is not configured in this environment. Using Wayfer Live Map engine.";
        }
        else if (!hostAllowed)
        {
            notice = $"Origin '{origin}' is not in GoogleMaps:AllowedReferrerHosts. Authorize '{origin}/*' in Google Cloud Console HTTP referrers if Google Maps blocks access.";
        }

        return new ClientMapsRuntimeConfig(
            HasGoogleApiKey: hasKey && hostAllowed,
            BrowserApiKey: hasKey && hostAllowed ? opts.ApiKey : null,
            MapId: string.IsNullOrWhiteSpace(opts.MapId) ? null : opts.MapId.Trim(),
            IsHostInConfiguredReferrers: hostAllowed,
            EnableFallback: opts.EnableResilientFallback,
            EnvironmentName: _env.EnvironmentName,
            CurrentOrigin: origin,
            DiagnosticNotice: notice);
    }

    private static bool IsPlaceholder(string? val)
    {
        if (string.IsNullOrWhiteSpace(val)) return true;
        var v = val.Trim();
        return v.StartsWith("YOUR_", StringComparison.OrdinalIgnoreCase) ||
               v.StartsWith("<", StringComparison.OrdinalIgnoreCase) ||
               v.Contains("REPLACE_ME", StringComparison.OrdinalIgnoreCase);
    }

    private static bool HostMatches(string host, string pattern)
    {
        var p = pattern.Trim();
        if (p.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) p = p[7..];
        if (p.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) p = p[8..];
        var slashIdx = p.IndexOf('/');
        if (slashIdx >= 0) p = p[..slashIdx];
        var colonIdx = p.IndexOf(':');
        if (colonIdx >= 0) p = p[..colonIdx];

        if (p == "*") return true;
        if (p.StartsWith("*.", StringComparison.Ordinal))
        {
            var suffix = p[1..]; // ".azurewebsites.net"
            return host.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) ||
                   host.Equals(p[2..], StringComparison.OrdinalIgnoreCase);
        }

        return host.Equals(p, StringComparison.OrdinalIgnoreCase);
    }
}
