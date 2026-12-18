using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Wafer.Services;

public record ZoomMeetingResult(
    bool Ok,
    bool Configured,
    string? JoinUrl,
    string? StartUrl,
    string? MeetingId,
    string? Password,
    string? Error);

public class ZoomCallService
{
    private readonly HttpClient _http;
    private readonly IConfiguration _config;

    public ZoomCallService(HttpClient http, IConfiguration config)
    {
        _http = http;
        _config = config;
    }

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(_config["Zoom:AccountId"]) &&
        !string.IsNullOrWhiteSpace(_config["Zoom:ClientId"]) &&
        !string.IsNullOrWhiteSpace(_config["Zoom:ClientSecret"]);

    public async Task<ZoomMeetingResult> CreateInstantCallAsync(string topic, bool isVideo)
    {
        var accountId = _config["Zoom:AccountId"]?.Trim();
        var clientId = _config["Zoom:ClientId"]?.Trim();
        var clientSecret = _config["Zoom:ClientSecret"]?.Trim();
        var oauthUrl = _config["Zoom:OAuthTokenUrl"]?.Trim();
        var apiBase = _config["Zoom:ApiBaseUrl"]?.Trim();
        if (string.IsNullOrWhiteSpace(oauthUrl)) oauthUrl = "https://zoom.us/oauth/token";
        if (string.IsNullOrWhiteSpace(apiBase)) apiBase = "https://api.zoom.us/v2";

        if (string.IsNullOrWhiteSpace(accountId) ||
            string.IsNullOrWhiteSpace(clientId) ||
            string.IsNullOrWhiteSpace(clientSecret))
        {
            return new ZoomMeetingResult(
                Ok: false,
                Configured: false,
                JoinUrl: null,
                StartUrl: null,
                MeetingId: null,
                Password: null,
                Error: "Zoom API credentials (Zoom:AccountId, Zoom:ClientId, Zoom:ClientSecret) are not configured in appsettings.json.");
        }

        try
        {
            var basicAuth = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{clientId}:{clientSecret}"));
            using var tokenReq = new HttpRequestMessage(
                HttpMethod.Post,
                $"{oauthUrl}?grant_type=account_credentials&account_id={Uri.EscapeDataString(accountId)}");
            tokenReq.Headers.Authorization = new AuthenticationHeaderValue("Basic", basicAuth);

            using var tokenRes = await _http.SendAsync(tokenReq);
            var tokenJson = await tokenRes.Content.ReadAsStringAsync();
            if (!tokenRes.IsSuccessStatusCode)
            {
                return new ZoomMeetingResult(false, true, null, null, null, null,
                    $"Zoom OAuth failed ({(int)tokenRes.StatusCode}).");
            }

            using var tokenDoc = JsonDocument.Parse(tokenJson);
            var accessToken = tokenDoc.RootElement.GetProperty("access_token").GetString();
            if (string.IsNullOrWhiteSpace(accessToken))
            {
                return new ZoomMeetingResult(false, true, null, null, null, null, "Zoom access token missing.");
            }

            var payload = new
            {
                topic = string.IsNullOrWhiteSpace(topic) ? "Wayfer Call" : topic,
                type = 1, // Instant meeting
                settings = new
                {
                    host_video = isVideo,
                    participant_video = isVideo,
                    join_before_host = true,
                    mute_upon_entry = false,
                    audio = "both",
                    auto_recording = "none"
                }
            };

            using var meetReq = new HttpRequestMessage(HttpMethod.Post, $"{apiBase.TrimEnd('/')}/users/me/meetings");
            meetReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            meetReq.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");

            using var meetRes = await _http.SendAsync(meetReq);
            var meetJson = await meetRes.Content.ReadAsStringAsync();
            if (!meetRes.IsSuccessStatusCode)
            {
                return new ZoomMeetingResult(false, true, null, null, null, null,
                    $"Zoom Create Meeting failed ({(int)meetRes.StatusCode}).");
            }

            using var meetDoc = JsonDocument.Parse(meetJson);
            var root = meetDoc.RootElement;
            var joinUrl = root.TryGetProperty("join_url", out var ju) ? ju.GetString() : null;
            var startUrl = root.TryGetProperty("start_url", out var su) ? su.GetString() : null;
            var meetingId = root.TryGetProperty("id", out var idEl) ? idEl.ToString() : null;
            var password = root.TryGetProperty("password", out var pw) ? pw.GetString() : null;

            return new ZoomMeetingResult(true, true, joinUrl, startUrl, meetingId, password, null);
        }
        catch (Exception ex)
        {
            return new ZoomMeetingResult(false, true, null, null, null, null, $"Zoom API error: {ex.Message}");
        }
    }
}
