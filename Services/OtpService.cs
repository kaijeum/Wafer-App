using System.Collections.Concurrent;
using System.Security.Cryptography;

namespace Wafer.Services;

public sealed class OtpChallenge
{
    public string ChallengeId { get; init; } = string.Empty;
    public string Code { get; init; } = string.Empty;
    public string Target { get; init; } = string.Empty;
    public string Purpose { get; init; } = "Login";
    public string? UserId { get; init; }
    public DateTime ExpiresAtUtc { get; init; }
    public int FailedAttempts { get; set; }
    public bool Used { get; set; }
    public bool LinkVerified { get; set; }
}

public class OtpService
{
    private readonly ConcurrentDictionary<string, OtpChallenge> _challenges = new();

    public OtpChallenge CreateChallenge(string target, string purpose, string? userId = null)
    {
        PruneExpired();
        var challengeId = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        var code = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();

        var challenge = new OtpChallenge
        {
            ChallengeId = challengeId,
            Code = code,
            Target = target.Trim(),
            Purpose = purpose,
            UserId = userId,
            ExpiresAtUtc = DateTime.UtcNow.AddMinutes(5)
        };

        _challenges[challengeId] = challenge;
        return challenge;
    }

    public OtpChallenge? GetChallenge(string? challengeId)
    {
        if (string.IsNullOrWhiteSpace(challengeId)) return null;
        return _challenges.TryGetValue(challengeId, out var c) ? c : null;
    }

    public bool MarkLinkVerified(string? challengeId)
    {
        if (string.IsNullOrWhiteSpace(challengeId) || !_challenges.TryGetValue(challengeId, out var c))
            return false;
        if (c.Used || DateTime.UtcNow > c.ExpiresAtUtc)
            return false;
        c.LinkVerified = true;
        return true;
    }

    public (bool Success, string? ErrorMessage, OtpChallenge? Challenge) Verify(string? challengeId, string? submittedCode)
    {
        if (string.IsNullOrWhiteSpace(challengeId) || !_challenges.TryGetValue(challengeId, out var challenge))
        {
            return (false, "Verification session expired. Please request a new code.", null);
        }

        if (challenge.Used)
        {
            return (false, "This verification code was already used. Request a new code.", challenge);
        }

        if (DateTime.UtcNow > challenge.ExpiresAtUtc)
        {
            return (false, "Verification code expired. Tap Re-send for a fresh code.", challenge);
        }

        if (challenge.FailedAttempts >= 5)
        {
            return (false, "Too many incorrect attempts. Please request a new code.", challenge);
        }

        var clean = (submittedCode ?? string.Empty).Trim();
        if (!string.Equals(clean, challenge.Code, StringComparison.Ordinal))
        {
            challenge.FailedAttempts++;
            var remaining = Math.Max(0, 5 - challenge.FailedAttempts);
            return (false, $"Invalid 6-digit code. {remaining} attempt(s) remaining.", challenge);
        }

        challenge.Used = true;
        return (true, null, challenge);
    }

    private void PruneExpired()
    {
        var cutoff = DateTime.UtcNow.AddMinutes(-15);
        foreach (var kv in _challenges)
        {
            if (kv.Value.ExpiresAtUtc < cutoff || kv.Value.Used)
                _challenges.TryRemove(kv.Key, out _);
        }
    }
}
