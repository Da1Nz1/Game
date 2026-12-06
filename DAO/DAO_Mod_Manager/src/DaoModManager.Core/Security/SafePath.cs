using System.Text.RegularExpressions;

namespace DaoModManager.Core.Security;

public static partial class SafePath
{
    public const int MaxRelativePathLength = 240;
    public const int MaxTotalPathLength = 1024;
    public const int MaxArchiveFiles = 100_000;
    public const long MaxSingleFileBytes = 2L * 1024 * 1024 * 1024;
    public const long MaxExtractedBytes = 6L * 1024 * 1024 * 1024;

    private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
        "CONIN$", "CONOUT$"
    };

    private static readonly char[] InvalidNameChars = ['<', '>', ':', '"', '|', '?', '*'];

    [GeneratedRegex(@"[\x00-\x1f]")]
    private static partial Regex ControlChars();

    /// <summary>
    /// Validates and canonicalises an archive-relative path. The returned value always uses '/'.
    /// </summary>
    public static string ValidateRelative(string? raw, bool allowEmpty = false)
    {
        if (raw is null) throw new PathSafetyException("PATH_UNSAFE", "路径为空。");
        var value = raw.Trim();
        if (value.Length == 0)
        {
            if (allowEmpty) return "";
            throw new PathSafetyException("PATH_UNSAFE", "路径为空。");
        }
        if (value is "." or "..")
            throw new PathSafetyException("PATH_UNSAFE", $"不允许的相对路径：{raw}");
        value = value.Replace('\\', '/');
        if (value.StartsWith('/') || value.StartsWith("//"))
            throw new PathSafetyException("PATH_UNSAFE", $"不允许绝对路径：{raw}");
        if (value.Length >= 2 && char.IsLetter(value[0]) && value[1] == ':')
            throw new PathSafetyException("PATH_UNSAFE", $"不允许盘符路径：{raw}");
        if (value.StartsWith("\\\\", StringComparison.Ordinal) || value.StartsWith(@"\\?\", StringComparison.Ordinal) ||
            value.StartsWith(@"\\.\", StringComparison.Ordinal))
            throw new PathSafetyException("PATH_UNSAFE", $"不允许设备或 UNC 路径：{raw}");
        if (ControlChars().IsMatch(value))
            throw new PathSafetyException("PATH_UNSAFE", "路径含控制字符。");

        var segments = value.Split('/');
        foreach (var segment in segments)
        {
            if (segment.Length == 0)
                throw new PathSafetyException("PATH_UNSAFE", $"路径含空目录段：{raw}");
            if (segment is "." or "..")
                throw new PathSafetyException("PATH_UNSAFE", $"路径含目录穿越：{raw}");
            if (segment.EndsWith(' ') || segment.EndsWith('.'))
                throw new PathSafetyException("PATH_UNSAFE", $"Windows 不接受以空格或句点结尾的名称：{raw}");
            if (segment.IndexOfAny(InvalidNameChars) >= 0)
                throw new PathSafetyException("PATH_UNSAFE", $"路径含 Windows 非法字符或备用数据流：{raw}");
            if (segment.Length > 240)
                throw new PathSafetyException("PATH_UNSAFE", $"名称过长：{segment[..32]}…");
            var stem = segment;
            var dot = stem.IndexOf('.');
            if (dot >= 0) stem = stem[..dot];
            if (ReservedNames.Contains(stem))
                throw new PathSafetyException("PATH_UNSAFE", $"Windows 保留设备名：{segment}");
        }

        var canonical = string.Join('/', segments);
        if (canonical.Length > MaxRelativePathLength)
            throw new PathSafetyException("PATH_UNSAFE", $"相对路径超过 {MaxRelativePathLength} 字符：{canonical}");
        return canonical;
    }

    public static string NormalizeRelative(string raw) => ValidateRelative(raw);

    /// <summary>
    /// Combines under a root and verifies lexical containment. Call <see cref="EnsureNoEscapingReparsePoint"/>.
    /// </summary>
    public static string CombineUnderRoot(string root, string relative)
    {
        if (string.IsNullOrWhiteSpace(root) || !Path.IsPathFullyQualified(root))
            throw new PathSafetyException("PATH_UNSAFE", "根目录必须是绝对路径。");
        var clean = ValidateRelative(relative);
        var rootFull = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var combined = Path.GetFullPath(Path.Combine(rootFull, clean.Replace('/', Path.DirectorySeparatorChar)));
        if (combined.Length > MaxTotalPathLength)
            throw new PathSafetyException("PATH_UNSAFE", $"完整路径超过 {MaxTotalPathLength} 字符。");
        if (!IsWithin(rootFull, combined))
            throw new PathSafetyException("PATH_UNSAFE", $"目标越出根目录：{relative}");
        return combined;
    }

    public static bool IsWithin(string root, string candidate)
    {
        var rootFull = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var candidateFull = Path.GetFullPath(candidate);
        return string.Equals(candidateFull, rootFull, StringComparison.OrdinalIgnoreCase) ||
               candidateFull.StartsWith(rootFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
               candidateFull.StartsWith(rootFull + Path.AltDirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    public static string RelativeToRoot(string root, string candidate)
    {
        var rootFull = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var candidateFull = Path.GetFullPath(candidate);
        if (!IsWithin(rootFull, candidateFull))
            throw new PathSafetyException("PATH_UNSAFE", "候选路径不在根目录内。");
        var rel = Path.GetRelativePath(rootFull, candidateFull);
        return ValidateRelative(rel.Replace('\\', '/'));
    }

    /// <summary>
    /// Rejects a reparse point below the selected root. The selected root itself may be a
    /// Known Folder redirect (OneDrive), which is permitted after the user confirms it.
    /// </summary>
    public static void EnsureNoEscapingReparsePoint(string root, string candidate)
    {
        var rootFull = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var candidateFull = Path.GetFullPath(candidate);
        if (!IsWithin(rootFull, candidateFull))
            throw new PathSafetyException("PATH_UNSAFE", "候选路径不在根目录内。");
        var relative = Path.GetRelativePath(rootFull, candidateFull);
        if (relative == ".") return;
        var current = rootFull;
        foreach (var part in relative.Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, part);
            if (!Directory.Exists(current) && !File.Exists(current)) break;
            var attrs = File.GetAttributes(current);
            if ((attrs & FileAttributes.ReparsePoint) != 0)
                throw new PathSafetyException("PATH_UNSAFE",
                    $"根目录内存在重解析点，拒绝跨目录写入：{Path.GetRelativePath(rootFull, current)}");
        }
    }

    public static void EnsureNoReparsePointsInTree(string root)
    {
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            AttributesToSkip = 0,
            IgnoreInaccessible = false,
            ReturnSpecialDirectories = false
        };
        foreach (var entry in Directory.EnumerateFileSystemEntries(root, "*", options))
        {
            var attrs = File.GetAttributes(entry);
            if ((attrs & FileAttributes.ReparsePoint) != 0)
                throw new PathSafetyException("PATH_UNSAFE", $"解包树中发现链接或重解析点：{Path.GetFileName(entry)}");
        }
    }

    public static bool LooksAbsolute(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        if (Path.IsPathFullyQualified(value)) return true;
        if (value.StartsWith("/") || value.StartsWith("\\\\") || value.StartsWith(@"\\?\", StringComparison.Ordinal))
            return true;
        return value.Length >= 2 && char.IsLetter(value[0]) && value[1] == ':';
    }
}

public sealed class PathSafetyException : Exception
{
    public string Code { get; }
    public PathSafetyException(string code, string message) : base(message) => Code = code;
}
