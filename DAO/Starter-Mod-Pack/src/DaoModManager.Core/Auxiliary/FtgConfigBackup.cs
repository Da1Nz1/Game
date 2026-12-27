using DaoModManager.Core.Util;

namespace DaoModManager.Core.Auxiliary;

/// <summary>一份可以还原的 FtG 设置。</summary>
public sealed record FtgSettingsVersion(string Folder, bool UsePreviousFiles, bool Absent, DateTime SavedUtc,
    FtgSizes? Sizes, string Fingerprint);

/// <summary>
/// 自动备份 FtG 设置文件夹，并支持还原到任意一份备份。
/// 配置器每次保存会把上一份留成“文件名~”，这些也算可还原的版本：
/// 玩家绕过管理器直接打开配置器时，改动前的设置只存在这里。
/// 只处理 packages/core/override/FTG_UIMOD 这一个文件夹；还原前会先把当前设置另存一份。
/// </summary>
public sealed class FtgConfigBackup
{
    private const string AbsentMarker = "_no_settings_before.txt";
    private const string ConversationFile = "FTG_UIMod_ConvDefaults.GDA";
    private const int MaxVersions = 10;
    private readonly string _store;

    public FtgConfigBackup(string userRoot, string dataRoot)
    {
        var root = Path.GetFullPath(userRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        ConfigFolder = Path.Combine(root, "packages", "core", "override", "FTG_UIMOD");
        _store = Path.Combine(Path.GetFullPath(dataRoot), "ftg-config-backups",
            Hashing.Sha256Text(root.ToLowerInvariant())[..12]);
    }

    public string ConfigFolder { get; }

    public FtgSizes? CurrentSizes => FtgSettingsReader.Read(Path.Combine(ConfigFolder, ConversationFile));

    /// <summary>备份当前设置；和最近一次备份相同时不重复保存。返回备份文件夹。</summary>
    public string Backup()
    {
        var latest = Stored("backup-*").FirstOrDefault();
        if (latest is not null && Fingerprint(latest, false) == Fingerprint(ConfigFolder, false)) return latest;
        return Store("backup-");
    }

    /// <summary>可以还原的版本，新的在前；内容和当前设置相同的不列出。</summary>
    public IReadOnlyList<FtgSettingsVersion> Versions()
    {
        var seen = new HashSet<string>(StringComparer.Ordinal) { Fingerprint(ConfigFolder, false) };
        return Stored("*").Where(d => !Path.GetFileName(d).StartsWith("tmp-", StringComparison.Ordinal))
            .SelectMany(folder => new[] { Describe(folder, false), Describe(folder, true) })
            .Append(Describe(ConfigFolder, true))
            .OfType<FtgSettingsVersion>()
            .OrderByDescending(v => v.SavedUtc)
            .Where(v => seen.Add(v.Fingerprint))
            .Take(MaxVersions).ToList();
    }

    public void Restore(FtgSettingsVersion version)
    {
        // 先在备份目录里拼好并核对，再动游戏的设置文件夹。
        string? staged = null;
        if (!version.Absent)
        {
            Directory.CreateDirectory(_store);
            staged = Path.Combine(_store, "tmp-" + Guid.NewGuid().ToString("N"));
            foreach (var (relative, source) in Files(version.Folder, version.UsePreviousFiles))
            {
                var target = Path.Combine(staged, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(source, target, false);
            }
            if (Fingerprint(staged, false) != version.Fingerprint)
                throw new IOException("这份备份在读取时发生了变化，没有还原。");
        }
        if (Directory.Exists(ConfigFolder))
        {
            RejectLink(ConfigFolder);
            Store("replaced-");
            Directory.Delete(ConfigFolder, true);
        }
        if (staged is not null)
        {
            CopyFolder(staged, ConfigFolder);
            Directory.Delete(staged, true);
        }
        if (Fingerprint(ConfigFolder, false) != version.Fingerprint)
            throw new IOException("还原后的设置与备份不一致，备份仍保留在：" + _store);
    }

    private FtgSettingsVersion? Describe(string folder, bool previous)
    {
        if (IsAbsent(folder))
            return previous || folder == ConfigFolder ? null
                : new FtgSettingsVersion(folder, false, true, Directory.GetCreationTimeUtc(folder), null, "absent");
        var files = Files(folder, previous);
        if (previous && !files.Any(f => f.Source.EndsWith('~'))) return null;
        return new FtgSettingsVersion(folder, previous, false, files.Max(f => File.GetLastWriteTimeUtc(f.Source)),
            FtgSettingsReader.Read(files.FirstOrDefault(f =>
                f.Relative.Equals(ConversationFile, StringComparison.OrdinalIgnoreCase)).Source ?? ""),
            Fingerprint(folder, previous));
    }

    private IEnumerable<string> Stored(string pattern) => Directory.Exists(_store)
        ? Directory.EnumerateDirectories(_store, pattern).OrderByDescending(x => x, StringComparer.Ordinal)
        : [];

    private string Store(string prefix)
    {
        Directory.CreateDirectory(_store);
        var stamp = DateTime.UtcNow;
        string final;
        while (Directory.Exists(final = Path.Combine(_store, prefix + stamp.ToString("yyyyMMdd-HHmmss-fff"))))
            stamp = stamp.AddMilliseconds(1);
        // 先写到临时文件夹再改名，中途失败不会留下看似完整的备份。
        var temp = Path.Combine(_store, "tmp-" + Guid.NewGuid().ToString("N"));
        if (Directory.Exists(ConfigFolder)) CopyFolder(ConfigFolder, temp);
        else
        {
            Directory.CreateDirectory(temp);
            File.WriteAllText(Path.Combine(temp, AbsentMarker), "no FTG_UIMOD folder existed");
        }
        Directory.Move(temp, final);
        return final;
    }

    private static bool IsAbsent(string folder) => !Directory.Exists(folder) ||
        File.Exists(Path.Combine(folder, AbsentMarker)) || !Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Any();

    /// <summary>设置文件列表；previous 为 true 时，有“文件名~”的改用那一份。</summary>
    private static List<(string Relative, string Source)> Files(string folder, bool previous)
    {
        RejectLink(folder);
        return Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Where(f => !f.EndsWith('~'))
            .Select(f => (Path.GetRelativePath(folder, f), previous && File.Exists(f + "~") ? f + "~" : f))
            .OrderBy(f => f.Item1, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static string Fingerprint(string folder, bool previous) => IsAbsent(folder) ? "absent"
        : "files:" + string.Join("|", Files(folder, previous)
            .Select(f => f.Relative.ToLowerInvariant() + "=" + Hashing.Sha256File(f.Source)));

    private static void CopyFolder(string from, string to)
    {
        RejectLink(from);
        Directory.CreateDirectory(to);
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target, false);
        }
    }

    private static void RejectLink(string folder)
    {
        if ((File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("FtG 设置文件夹是一个链接，管理器不会改动它：" + folder);
    }
}
