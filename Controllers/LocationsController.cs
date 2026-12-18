using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Wafer.Services;

namespace Wafer.Controllers;

[AllowAnonymous]
[ApiController]
[Route("api/locations")]
public class LocationsController : ControllerBase
{
    private const string HttpUserAgent = "WayferCommuterApp/2.0 (contact: wayfertech@gmail.com)";
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly GoogleMapsService _googleMaps;

    public LocationsController(IHttpClientFactory httpClientFactory, GoogleMapsService googleMaps)
    {
        _httpClientFactory = httpClientFactory;
        _googleMaps = googleMaps;
    }

    [HttpGet("maps-status")]
    public IActionResult MapsStatus()
    {
        var cfg = _googleMaps.GetClientConfig(HttpContext);
        return Ok(new
        {
            hasGoogleApiKey = cfg.HasGoogleApiKey,
            isHostInConfiguredReferrers = cfg.IsHostInConfiguredReferrers,
            enableFallback = cfg.EnableFallback,
            environment = cfg.EnvironmentName,
            origin = cfg.CurrentOrigin,
            notice = cfg.DiagnosticNotice
        });
    }

    public sealed record PlaceSuggestion(
        string Name,
        string Subtitle,
        string FullAddress,
        double Lat,
        double Lon,
        string Category,
        double? DistanceKm = null);

    private static readonly List<PlaceSuggestion> ManilaPlaces = new()
    {
        new("Anonas St, Sta. Mesa", "Sta. Mesa, Manila", "Anonas St, Sta. Mesa, Manila, Metro Manila", 14.5995, 121.0114, "street"),
        new("PUP Main Campus (A. Mabini)", "Sta. Mesa, Manila", "Polytechnic University of the Philippines, Anonas St, Sta. Mesa, Manila", 14.5979, 121.0108, "school"),
        new("Pureza LRT-2 Station", "Magsaysay Blvd, Sta. Mesa", "Pureza LRT-2 Station, Ramon Magsaysay Blvd, Sta. Mesa, Manila", 14.6016, 121.0052, "transit"),
        new("V. Mapa LRT-2 Station", "Sta. Mesa, Manila", "V. Mapa LRT-2 Station, Ramon Magsaysay Blvd, Sta. Mesa, Manila", 14.6040, 121.0172, "transit"),
        new("SM City Sta. Mesa", "Doña Imelda, Quezon City", "SM City Sta. Mesa, Ramon Magsaysay Blvd cor. Araneta Ave, QC", 14.6042, 121.0191, "mall"),
        new("Teresa St, Sta. Mesa", "Sta. Mesa, Manila", "Teresa St, Sta. Mesa, Manila, Metro Manila", 14.5982, 121.0095, "street"),
        new("Nagtahan Rotonda", "Sampaloc, Manila", "Nagtahan Rotonda, Mabini Bridge, Sampaloc, Manila", 14.5988, 120.9972, "landmark"),
        new("Legarda LRT-2 Station", "Sampaloc, Manila", "Legarda LRT-2 Station, Recto Ave, Sampaloc, Manila", 14.6009, 120.9926, "transit"),
        new("CEU Mendiola", "San Miguel, Manila", "Centro Escolar University, 9 Mendiola St, San Miguel, Manila", 14.5990, 120.9912, "school"),
        new("FEU Manila (Morayta)", "Sampaloc, Manila", "Far Eastern University, Nicanor Reyes St, Sampaloc, Manila", 14.6038, 120.9886, "school"),
        new("UST España Blvd", "Sampaloc, Manila", "University of Santo Tomas, España Blvd, Sampaloc, Manila", 14.6098, 120.9893, "school"),
        new("UE Manila (Recto)", "Sampaloc, Manila", "University of the East, 2219 C.M. Recto Ave, Sampaloc, Manila", 14.6019, 120.9884, "school"),
        new("Sampaloc, Manila", "Manila District", "Sampaloc, Manila, Metro Manila", 14.6095, 120.9917, "area"),
        new("Robinsons Magnolia", "New Manila, Quezon City", "Robinsons Magnolia, Aurora Blvd cor. Doña Hemady St, QC", 14.6143, 121.0378, "mall"),
        new("Gilmore LRT-2 Station", "New Manila, Quezon City", "Gilmore LRT-2 Station, Aurora Blvd, Quezon City", 14.6134, 121.0342, "transit"),
        new("Betty Go-Belmonte LRT-2", "Cubao, Quezon City", "Betty Go-Belmonte LRT-2 Station, Aurora Blvd, Quezon City", 14.6185, 121.0427, "transit"),
        new("Araneta City Gateway Mall", "Cubao, Quezon City", "Gateway Mall, Araneta City, Cubao, Quezon City", 14.6213, 121.0531, "mall"),
        new("Cubao MRT-3 / LRT-2 Hub", "Cubao, Quezon City", "Araneta Center-Cubao Station, EDSA, Quezon City", 14.6194, 121.0511, "transit"),
        new("SM City Manila", "Ermita, Manila", "SM City Manila, Natividad Lopez St, Ermita, Manila", 14.5898, 120.9815, "mall"),
        new("Intramuros (Manila Cathedral)", "Intramuros, Manila", "Intramuros, Manila, Metro Manila", 14.5917, 120.9734, "landmark"),
        new("DLSU Taft Avenue", "Malate, Manila", "De La Salle University, 2401 Taft Ave, Malate, Manila", 14.5648, 120.9932, "school"),
        new("Vito Cruz LRT-1 Station", "Malate, Manila", "Vito Cruz LRT-1 Station, Taft Ave, Malate, Manila", 14.5633, 120.9946, "transit"),
        new("Robinsons Place Manila", "Ermita, Manila", "Robinsons Place Manila, Pedro Gil St, Ermita, Manila", 14.5761, 120.9835, "mall"),
        new("Greenhills Shopping Center", "San Juan City", "Greenhills Shopping Center, Ortigas Ave, San Juan", 14.6020, 121.0497, "mall"),
        new("SM Megamall", "Ortigas Center, Mandaluyong", "SM Megamall, EDSA cor. Julia Vargas Ave, Mandaluyong", 14.5847, 121.0567, "mall"),
        new("Ortigas Center (Robinsons Galleria)", "Ortigas, Quezon City", "Robinsons Galleria, EDSA cor. Ortigas Ave, QC", 14.5903, 121.0587, "mall"),
        new("Shaw Boulevard MRT-3", "Mandaluyong City", "Shaw Boulevard MRT-3 Station, EDSA, Mandaluyong", 14.5812, 121.0537, "transit"),
        new("Ayala Triangle Gardens", "Makati CBD", "Ayala Triangle Gardens, Ayala Ave, Makati City", 14.5572, 121.0238, "landmark"),
        new("Glorietta / Ayala Center", "Makati CBD", "Glorietta Mall, Ayala Center, Makati City", 14.5508, 121.0252, "mall"),
        new("Greenbelt Mall", "Legazpi Village, Makati", "Greenbelt, Paseo de Roxas, Makati City", 14.5523, 121.0209, "mall"),
        new("BGC High Street", "Bonifacio Global City, Taguig", "Bonifacio High Street, 9th Ave, BGC, Taguig", 14.5509, 121.0507, "landmark"),
        new("Uptown Mall BGC", "Bonifacio Global City, Taguig", "Uptown Bonifacio, 36th St, BGC, Taguig", 14.5565, 121.0544, "mall"),
        new("Ateneo de Manila University", "Katipunan, Quezon City", "Ateneo de Manila University, Katipunan Ave, Loyola Heights, QC", 14.6392, 121.0777, "school"),
        new("UP Diliman (Oblation Plaza)", "Diliman, Quezon City", "University of the Philippines Diliman, Quezon City", 14.6549, 121.0649, "school"),
        new("Trinoma / North EDSA", "Bagong Pag-asa, Quezon City", "TriNoma Mall, North Ave cor. EDSA, Quezon City", 14.6531, 121.0332, "mall"),
        new("SM City North EDSA", "Quezon City", "SM City North EDSA, North Ave, Quezon City", 14.6565, 121.0297, "mall"),
        new("Eastwood Citywalk", "Bagumbayan, Quezon City", "Eastwood City, E. Rodriguez Jr. Ave, Quezon City", 14.6092, 121.0796, "mall"),
        new("SM Mall of Asia (MOA)", "Bay City, Pasay", "SM Mall of Asia, Seaside Blvd, Pasay City", 14.5351, 120.9822, "mall"),
        new("NAIA Terminal 3", "Pasay City", "Ninoy Aquino International Airport Terminal 3, Pasay City", 14.5197, 121.0195, "airport")
    };

    [HttpGet("search")]
    public async Task<IActionResult> Search(
        [FromQuery] string? q = null,
        [FromQuery] double lat = 14.5995,
        [FromQuery] double lon = 121.0114,
        CancellationToken ct = default)
    {
        var query = (q ?? string.Empty).Trim();

        // Curated instant matches so short queries or offline mode always work smoothly
        var localMatches = ManilaPlaces
            .Where(p => string.IsNullOrEmpty(query) ||
                        p.Name.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                        p.Subtitle.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                        p.FullAddress.Contains(query, StringComparison.OrdinalIgnoreCase))
            .Select(p => p with { DistanceKm = Math.Round(FareCalculator.CalculateHaversineKm(lat, lon, p.Lat, p.Lon), 2) })
            .OrderBy(p => p.DistanceKm)
            .Take(6)
            .ToList();

        if (query.Length < 2)
        {
            return Ok(localMatches);
        }

        var results = new List<PlaceSuggestion>();
        var googleKey = _googleMaps.GetServerGeocodingKey();
        if (!string.IsNullOrWhiteSpace(googleKey))
        {
            try
            {
                using var gCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                gCts.CancelAfter(TimeSpan.FromMilliseconds(2400));
                var gClient = _httpClientFactory.CreateClient();
                var gUrl = string.Create(
                    CultureInfo.InvariantCulture,
                    $"https://maps.googleapis.com/maps/api/geocode/json?address={Uri.EscapeDataString(query)}&components=country:PH&key={Uri.EscapeDataString(googleKey)}");
                var gResp = await gClient.GetAsync(gUrl, gCts.Token);
                if (gResp.IsSuccessStatusCode)
                {
                    await using var gStream = await gResp.Content.ReadAsStreamAsync(gCts.Token);
                    using var gDoc = await JsonDocument.ParseAsync(gStream, cancellationToken: gCts.Token);
                    if (gDoc.RootElement.TryGetProperty("status", out var st) && st.GetString() == "OK" &&
                        gDoc.RootElement.TryGetProperty("results", out var gResults))
                    {
                        foreach (var item in gResults.EnumerateArray().Take(6))
                        {
                            if (!item.TryGetProperty("geometry", out var geom) ||
                                !geom.TryGetProperty("location", out var loc)) continue;
                            var pLat = loc.GetProperty("lat").GetDouble();
                            var pLon = loc.GetProperty("lng").GetDouble();
                            var formatted = GetStr(item, "formatted_address") ?? query;
                            var parts = formatted.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                            var name = parts.FirstOrDefault() ?? query;
                            var subtitle = string.Join(", ", parts.Skip(1).Take(3));
                            results.Add(new PlaceSuggestion(
                                Name: name,
                                Subtitle: string.IsNullOrWhiteSpace(subtitle) ? "Philippines" : subtitle,
                                FullAddress: formatted,
                                Lat: pLat,
                                Lon: pLon,
                                Category: "pin",
                                DistanceKm: Math.Round(FareCalculator.CalculateHaversineKm(lat, lon, pLat, pLon), 2)));
                        }
                    }
                }
            }
            catch
            {
                // Fall back to Photon/Nominatim/local hubs if Google Geocoding key is restricted by HTTP referrer or unreachable
            }
        }

        if (results.Count < 3)
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromMilliseconds(2600));

            var client = _httpClientFactory.CreateClient();
            client.DefaultRequestHeaders.UserAgent.ParseAdd(HttpUserAgent);

            var photonUrl = string.Create(
                CultureInfo.InvariantCulture,
                $"https://photon.komoot.io/api/?q={Uri.EscapeDataString(query)}&lat={lat}&lon={lon}&limit=7&lang=en");

            var resp = await client.GetAsync(photonUrl, cts.Token);
            if (resp.IsSuccessStatusCode)
            {
                await using var stream = await resp.Content.ReadAsStreamAsync(cts.Token);
                using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cts.Token);

                if (doc.RootElement.TryGetProperty("features", out var features))
                {
                    foreach (var feat in features.EnumerateArray())
                    {
                        if (!feat.TryGetProperty("geometry", out var geom) ||
                            !geom.TryGetProperty("coordinates", out var coords) ||
                            coords.GetArrayLength() < 2)
                            continue;

                        var pLon = coords[0].GetDouble();
                        var pLat = coords[1].GetDouble();
                        var props = feat.GetProperty("properties");

                        var name = GetStr(props, "name")
                                   ?? GetStr(props, "street")
                                   ?? GetStr(props, "district")
                                   ?? GetStr(props, "city")
                                   ?? query;
                        var street = GetStr(props, "street");
                        var district = GetStr(props, "district") ?? GetStr(props, "suburb");
                        var city = GetStr(props, "city") ?? GetStr(props, "state");
                        var country = GetStr(props, "country");

                        var subtitleParts = new[] { street, district, city, country }
                            .Where(s => !string.IsNullOrWhiteSpace(s) && !string.Equals(s, name, StringComparison.OrdinalIgnoreCase))
                            .Distinct(StringComparer.OrdinalIgnoreCase)
                            .Take(3)
                            .ToArray();

                        var subtitle = subtitleParts.Length > 0 ? string.Join(", ", subtitleParts) : "Metro Manila, Philippines";
                        var fullAddress = string.IsNullOrWhiteSpace(subtitle) ? name : $"{name}, {subtitle}";
                        var osmValue = GetStr(props, "osm_value") ?? "place";

                        results.Add(new PlaceSuggestion(
                            Name: name,
                            Subtitle: subtitle,
                            FullAddress: fullAddress,
                            Lat: pLat,
                            Lon: pLon,
                            Category: MapCategory(osmValue),
                            DistanceKm: Math.Round(FareCalculator.CalculateHaversineKm(lat, lon, pLat, pLon), 2)));
                    }
                }
            }
        }
        catch
        {
            // Swallow network/timeout errors and fall through to Nominatim/local fallback
        }

        // If Photon returned sparse results, try Nominatim quickly
        if (results.Count < 2)
        {
            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(TimeSpan.FromMilliseconds(2200));

                var client = _httpClientFactory.CreateClient();
                client.DefaultRequestHeaders.UserAgent.ParseAdd(HttpUserAgent);

                var nomUrl = $"https://nominatim.openstreetmap.org/search?format=jsonv2&q={Uri.EscapeDataString(query)}&countrycodes=ph&limit=5";
                var resp = await client.GetAsync(nomUrl, cts.Token);
                if (resp.IsSuccessStatusCode)
                {
                    await using var stream = await resp.Content.ReadAsStreamAsync(cts.Token);
                    using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cts.Token);
                    foreach (var item in doc.RootElement.EnumerateArray())
                    {
                        if (!double.TryParse(item.GetProperty("lat").GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var pLat) ||
                            !double.TryParse(item.GetProperty("lon").GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var pLon))
                            continue;

                        var display = item.GetProperty("display_name").GetString() ?? query;
                        var parts = display.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                        var name = parts.FirstOrDefault() ?? query;
                        var subtitle = string.Join(", ", parts.Skip(1).Take(3));

                        results.Add(new PlaceSuggestion(
                            Name: name,
                            Subtitle: subtitle,
                            FullAddress: string.IsNullOrWhiteSpace(subtitle) ? name : $"{name}, {subtitle}",
                            Lat: pLat,
                            Lon: pLon,
                            Category: MapCategory(item.TryGetProperty("type", out var t) ? t.GetString() ?? "place" : "place"),
                            DistanceKm: Math.Round(FareCalculator.CalculateHaversineKm(lat, lon, pLat, pLon), 2)));
                    }
                }
            }
            catch
            {
                // Fallback safely to curated list below
            }
        }

        // Merge local Manila matches first if they closely match query, then remote API results deduplicated
        var merged = new List<PlaceSuggestion>();
        foreach (var item in localMatches.Concat(results))
        {
            var isDuplicate = merged.Any(existing =>
                FareCalculator.CalculateHaversineKm(existing.Lat, existing.Lon, item.Lat, item.Lon) < 0.08 &&
                existing.Name.Equals(item.Name, StringComparison.OrdinalIgnoreCase));
            if (!isDuplicate)
            {
                merged.Add(item);
            }
            if (merged.Count >= 8) break;
        }

        return Ok(merged);
    }

    [HttpGet("reverse")]
    public async Task<IActionResult> Reverse(
        [FromQuery] double lat,
        [FromQuery] double lon,
        CancellationToken ct = default)
    {
        var googleKey = _googleMaps.GetServerGeocodingKey();
        if (!string.IsNullOrWhiteSpace(googleKey))
        {
            try
            {
                using var gCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                gCts.CancelAfter(TimeSpan.FromMilliseconds(2200));
                var gClient = _httpClientFactory.CreateClient();
                var gUrl = string.Create(
                    CultureInfo.InvariantCulture,
                    $"https://maps.googleapis.com/maps/api/geocode/json?latlng={lat},{lon}&key={Uri.EscapeDataString(googleKey)}");
                var gResp = await gClient.GetAsync(gUrl, gCts.Token);
                if (gResp.IsSuccessStatusCode)
                {
                    await using var gStream = await gResp.Content.ReadAsStreamAsync(gCts.Token);
                    using var gDoc = await JsonDocument.ParseAsync(gStream, cancellationToken: gCts.Token);
                    if (gDoc.RootElement.TryGetProperty("status", out var st) && st.GetString() == "OK" &&
                        gDoc.RootElement.TryGetProperty("results", out var gRes) && gRes.GetArrayLength() > 0)
                    {
                        var formatted = GetStr(gRes[0], "formatted_address");
                        if (!string.IsNullOrWhiteSpace(formatted))
                        {
                            var parts = formatted.Split(',', StringSplitOptions.TrimEntries);
                            return Ok(new { address = string.Join(", ", parts.Take(3)), lat, lon });
                        }
                    }
                }
            }
            catch
            {
                // Fall back to Nominatim / local landmark
            }
        }

        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromMilliseconds(2400));

            var client = _httpClientFactory.CreateClient();
            client.DefaultRequestHeaders.UserAgent.ParseAdd(HttpUserAgent);

            var url = string.Create(
                CultureInfo.InvariantCulture,
                $"https://nominatim.openstreetmap.org/reverse?format=jsonv2&lat={lat}&lon={lon}&zoom=18");
            var resp = await client.GetAsync(url, cts.Token);
            if (resp.IsSuccessStatusCode)
            {
                await using var stream = await resp.Content.ReadAsStreamAsync(cts.Token);
                using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cts.Token);
                var root = doc.RootElement;

                string? shortLabel = null;
                if (root.TryGetProperty("address", out var addr))
                {
                    var road = GetStr(addr, "road") ?? GetStr(addr, "pedestrian") ?? GetStr(addr, "amenity");
                    var suburb = GetStr(addr, "suburb") ?? GetStr(addr, "neighbourhood") ?? GetStr(addr, "quarter");
                    var city = GetStr(addr, "city") ?? GetStr(addr, "town") ?? GetStr(addr, "municipality");
                    var parts = new[] { road, suburb, city }.Where(s => !string.IsNullOrWhiteSpace(s)).Distinct().ToArray();
                    if (parts.Length > 0) shortLabel = string.Join(", ", parts);
                }

                if (string.IsNullOrWhiteSpace(shortLabel) && root.TryGetProperty("display_name", out var dn))
                {
                    var parts = (dn.GetString() ?? "").Split(',', StringSplitOptions.TrimEntries);
                    shortLabel = string.Join(", ", parts.Take(3));
                }

                if (!string.IsNullOrWhiteSpace(shortLabel))
                {
                    return Ok(new { address = shortLabel, lat, lon });
                }
            }
        }
        catch
        {
            // Fall through to nearest landmark fallback
        }

        var nearest = ManilaPlaces
            .Select(p => new { Place = p, Dist = FareCalculator.CalculateHaversineKm(lat, lon, p.Lat, p.Lon) })
            .OrderBy(x => x.Dist)
            .First();

        var fallbackLabel = nearest.Dist < 0.35
            ? nearest.Place.Name
            : string.Create(CultureInfo.InvariantCulture, $"Near {nearest.Place.Name} ({lat:F4}, {lon:F4})");

        return Ok(new { address = fallbackLabel, lat, lon });
    }

    [HttpGet("route")]
    public async Task<IActionResult> Route(
        [FromQuery] double fromLat,
        [FromQuery] double fromLon,
        [FromQuery] double toLat,
        [FromQuery] double toLon,
        [FromQuery] int seaterTier = 4,
        CancellationToken ct = default)
    {
        if (!FareCalculator.IsSupportedVehicleTier(seaterTier))
        {
            return BadRequest(new { error = "Unsupported vehicle type. Only 4-Seater and 6-Seater options are allowed." });
        }

        double? roadKm = null;
        double? durationMins = null;
        List<double[]>? coordinates = null;
        var source = "estimate";

        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromMilliseconds(2800));

            var client = _httpClientFactory.CreateClient();
            client.DefaultRequestHeaders.UserAgent.ParseAdd(HttpUserAgent);

            var osrmUrl = string.Create(
                CultureInfo.InvariantCulture,
                $"https://router.project-osrm.org/route/v1/driving/{fromLon},{fromLat};{toLon},{toLat}?overview=full&geometries=geojson");

            var resp = await client.GetAsync(osrmUrl, cts.Token);
            if (resp.IsSuccessStatusCode)
            {
                await using var stream = await resp.Content.ReadAsStreamAsync(cts.Token);
                using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cts.Token);

                if (doc.RootElement.TryGetProperty("routes", out var routes) && routes.GetArrayLength() > 0)
                {
                    var route = routes[0];
                    roadKm = Math.Round(route.GetProperty("distance").GetDouble() / 1000.0, 2);
                    // OSRM returns free-flow duration; apply realistic 1.45x Metro Manila traffic factor
                    durationMins = Math.Max(3, Math.Round((route.GetProperty("duration").GetDouble() / 60.0) * 1.45));

                    if (route.TryGetProperty("geometry", out var geom) &&
                        geom.TryGetProperty("coordinates", out var coords))
                    {
                        coordinates = new List<double[]>();
                        foreach (var pt in coords.EnumerateArray())
                        {
                            // GeoJSON is [lon, lat]; Leaflet wants [lat, lon]
                            coordinates.Add(new[] { pt[1].GetDouble(), pt[0].GetDouble() });
                        }
                    }

                    source = "osrm";
                }
            }
        }
        catch
        {
            // Fall through to local Haversine route estimate
        }

        if (!roadKm.HasValue || coordinates == null || coordinates.Count < 2)
        {
            var straightKm = FareCalculator.CalculateHaversineKm(fromLat, fromLon, toLat, toLon);
            roadKm = FareCalculator.EstimateRoadDistanceKm(straightKm);
            durationMins = FareCalculator.EstimateDurationMinutes(roadKm.Value);

            var midLat = (fromLat + toLat) / 2.0 + (toLon - fromLon) * 0.08;
            var midLon = (fromLon + toLon) / 2.0 - (toLat - fromLat) * 0.08;
            coordinates = new List<double[]>
            {
                new[] { fromLat, fromLon },
                new[] { midLat, midLon },
                new[] { toLat, toLon }
            };
        }

        var fare4 = FareCalculator.CalculateGrabFare(roadKm.Value, durationMins, 4);
        var fare6 = FareCalculator.CalculateGrabFare(roadKm.Value, durationMins, 6);
        var activeFare = seaterTier == 6 ? fare6 : fare4;

        return Ok(new
        {
            source,
            distanceKm = activeFare.DistanceKm,
            durationMinutes = activeFare.DurationMinutes,
            recommendedRadiusKm = activeFare.RecommendedRadiusKm,
            coordinates,
            fare4,
            fare6
        });
    }

    private static string? GetStr(JsonElement elem, string propName)
    {
        if (elem.TryGetProperty(propName, out var prop) && prop.ValueKind == JsonValueKind.String)
        {
            var val = prop.GetString();
            return string.IsNullOrWhiteSpace(val) ? null : val;
        }
        return null;
    }

    private static string MapCategory(string raw) => raw.ToLowerInvariant() switch
    {
        "university" or "college" or "school" => "school",
        "station" or "halt" or "subway_entrance" or "bus_stop" or "transit" => "transit",
        "mall" or "supermarket" or "department_store" or "marketplace" => "mall",
        "aerodrome" or "airport" => "airport",
        _ => "pin"
    };
}
