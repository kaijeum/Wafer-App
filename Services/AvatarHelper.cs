namespace Wafer.Services;

/// <summary>
/// Shared helpers so every screen renders a user's photo the same way,
/// falling back to their initials on a deterministic brand gradient.
/// </summary>
public static class AvatarHelper
{
    private static readonly string[] Gradients =
    {
        "linear-gradient(135deg,#CA7B42,#823919)",
        "linear-gradient(135deg,#823919,#521908)",
        "linear-gradient(135deg,#E0875A,#B5482A)",
        "linear-gradient(135deg,#B98A5E,#6E4426)",
        "linear-gradient(135deg,#D9616F,#9E2A3A)",
        "linear-gradient(135deg,#9B5A32,#4A1607)"
    };

    public static string Initials(string? fullName)
    {
        if (string.IsNullOrWhiteSpace(fullName)) return "WF";
        var parts = fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var initials = string.Concat(parts.Take(2).Select(w => char.ToUpperInvariant(w[0])));
        return string.IsNullOrWhiteSpace(initials) ? "WF" : initials;
    }

    public static string FirstName(string? fullName)
    {
        if (string.IsNullOrWhiteSpace(fullName)) return "Wayfriend";
        return fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "Wayfriend";
    }

    public static string GradientFor(string? seed)
    {
        if (string.IsNullOrEmpty(seed)) return Gradients[0];
        unchecked
        {
            var hash = 17;
            foreach (var c in seed) hash = hash * 31 + c;
            return Gradients[Math.Abs(hash % Gradients.Length)];
        }
    }

    public static string? CleanUrl(string? url) =>
        string.IsNullOrWhiteSpace(url) ? null : url.Trim();
}

/// <summary>View model for the shared _Avatar partial.</summary>
public sealed record AvatarModel(
    string? Url,
    string? Name,
    int Size = 44,
    string? Seed = null,
    string? CssClass = null,
    bool Ring = false);
