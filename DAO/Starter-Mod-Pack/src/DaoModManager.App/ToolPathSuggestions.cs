using DaoModManager.Core.Security;
using DaoModManager.Core.Util;

namespace DaoModManager.App;

internal static class ToolPathSuggestions
{
    /// <summary>整合包 extras 里附带的工具；只返回路径，是否运行仍由玩家确认。</summary>
    public static string? FindBundled(AppHost host, params string[] relativePath)
    {
        var managerParent = Directory.GetParent(AppContext.BaseDirectory.TrimEnd(
            Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))?.FullName;
        foreach (var root in new[] { host.PackRoot, managerParent })
        {
            if (string.IsNullOrWhiteSpace(root)) continue;
            var candidate = Path.Combine(root, "extras", Path.Combine(relativePath));
            if (File.Exists(candidate)) return candidate;
        }
        return null;
    }

    public static string? Find(AppHost host, string fileName)
    {
        var excluded = new[] { host.DataRoot, host.PackRoot, host.Profile?.GameRoot, host.Profile?.UserRoot };
        var roots = new List<string?>
        {
            host.Settings.DownloadDirectory,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")
        };
        roots.AddRange(DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed)
            .Select(d => Path.Combine(d.RootDirectory.FullName, "BaiduNetdiskDownload")));
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true, MaxRecursionDepth = 7, IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System
        };
        foreach (var root in roots.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                var candidates = Directory.EnumerateFiles(root!, fileName, options)
                    .Where(path => !excluded.Any(dir => !string.IsNullOrWhiteSpace(dir) && SafePath.IsWithin(dir, path)))
                    .Where(path => !IsInsidePack(path)).Take(9).ToArray();
                if (candidates.Length == 0) continue;
                if (candidates.Length > 8 || candidates.Select(Hashing.Sha256File)
                        .Distinct(StringComparer.OrdinalIgnoreCase).Count() != 1) return null;
                return candidates.OrderBy(path => path, StringComparer.OrdinalIgnoreCase).First();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
        }
        return null;
    }

    private static bool IsInsidePack(string path)
    {
        for (var dir = Directory.GetParent(path); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "pack.json"))) return true;
        return false;
    }
}
