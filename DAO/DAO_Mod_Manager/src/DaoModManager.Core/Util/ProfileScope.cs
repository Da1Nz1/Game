using DaoModManager.Core.Models;

namespace DaoModManager.Core.Util;

public static class ProfileScope
{
    public static string ComputeKey(AppProfile profile) =>
        ComputeKey(profile.GameRoot, profile.UserRoot);

    public static string ComputeKey(string? gameRoot, string? userRoot) =>
        Hashing.Sha256Text("profile-v1\nGAME=" + Normalize(gameRoot) + "\nUSER=" + Normalize(userRoot));

    public static string Normalize(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return "";
        try
        {
            return Path.GetFullPath(path).TrimEnd('\\', '/').ToUpperInvariant();
        }
        catch
        {
            return path.Trim().TrimEnd('\\', '/').ToUpperInvariant();
        }
    }

    public static bool Matches(AppProfile profile, string? profileKey, string? gameRoot, string? userRoot)
    {
        var key = ComputeKey(profile);
        if (!string.IsNullOrWhiteSpace(profileKey))
            return string.Equals(key, profileKey, StringComparison.OrdinalIgnoreCase);
        // 1.0.0 transactions carried absolute roots but no profile key. They are safe to
        // associate only when both roots match exactly.
        return !string.IsNullOrWhiteSpace(gameRoot) && !string.IsNullOrWhiteSpace(userRoot) &&
               string.Equals(Normalize(profile.GameRoot), Normalize(gameRoot), StringComparison.Ordinal) &&
               string.Equals(Normalize(profile.UserRoot), Normalize(userRoot), StringComparison.Ordinal);
    }
}
