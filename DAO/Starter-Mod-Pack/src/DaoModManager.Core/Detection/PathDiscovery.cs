using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using DaoModManager.Core.Models;
using Microsoft.Win32;

namespace DaoModManager.Core.Detection;

public sealed partial class PathDiscovery
{
    public const int DaoAppId = 47810;
    public const string DaoInstallDirName = "Dragon Age Ultimate Edition";

    private readonly Func<string, bool> _fileExists;
    private readonly Func<string, bool> _dirExists;

    public PathDiscovery(Func<string, bool>? fileExists = null, Func<string, bool>? dirExists = null)
    {
        _fileExists = fileExists ?? File.Exists;
        _dirExists = dirExists ?? Directory.Exists;
    }

    public PathDiscoveryResult Discover()
    {
        var result = new PathDiscoveryResult();
        var steamPaths = new List<string>();
        string? regSteam = TryReadSteamRegistry();
        if (!string.IsNullOrEmpty(regSteam)) steamPaths.Add(regSteam);
        steamPaths.AddRange(CommonSteamPaths());
        var distinctSteam = DistinctExistingDirs(steamPaths);
        result.SteamPath = distinctSteam.FirstOrDefault(x=>_fileExists(Path.Combine(x,"steam.exe"))) ?? distinctSteam.FirstOrDefault();
        if (distinctSteam.Count == 0)
            result.Warnings.Add("未找到 Steam 安装目录；可在设置中手动选择游戏目录。");
        else if (distinctSteam.Count > 1)
            result.Warnings.Add("检测到多个 Steam 安装位置，将逐一核对游戏清单。");

        var libraryRoots = new List<string>();
        foreach (var steam in distinctSteam)
        {
            libraryRoots.Add(steam);
            var vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
            if (_fileExists(vdf))
            {
                try
                {
                    var parsed = ParseLibraryFolders(ReadSteamText(vdf));
                    libraryRoots.AddRange(parsed);
                    foreach (var l in parsed)
                    {
                        if (!result.Libraries.Contains(l, StringComparer.OrdinalIgnoreCase))
                            result.Libraries.Add(l);
                    }
                }
                catch (Exception ex)
                {
                    result.Warnings.Add($"读取 libraryfolders.vdf 失败：{ex.Message}");
                }
            }
        }

        foreach (var library in libraryRoots.Where(_dirExists)
                     .Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!result.Libraries.Contains(library, StringComparer.OrdinalIgnoreCase))
                result.Libraries.Add(library);
            var manifest = Path.Combine(library, "steamapps", "appmanifest_47810.acf");
            var steamApps = Path.Combine(library, "steamapps");
            if (!_fileExists(manifest))
            {
                result.GameCandidates.Add(new PathCandidate
                {
                    Path = Path.Combine(steamApps, "common", DaoInstallDirName),
                    IsValid = false,
                    Source = "Steam 库清单",
                    Evidence = "未找到 appmanifest_47810.acf；不能仅凭目录名认定游戏。"
                });
                continue;
            }
            try
            {
                var fields = ParseKeyValues(ReadSteamText(manifest));
                var installDir = fields.GetValueOrDefault("installdir") ?? "";
                if (!ValidInstallDir(installDir) ||
                    (fields.TryGetValue("appid", out var appId) && appId != "47810"))
                {
                    result.GameCandidates.Add(new PathCandidate
                    {
                        Path = Path.Combine(steamApps, "common"),
                        IsValid = false,
                        Source = "Steam 清单",
                        Evidence = "appmanifest_47810.acf 安装目录无效或游戏编号不符。"
                    });
                    continue;
                }
                var candidate = Path.Combine(steamApps, "common", installDir);
                var validation = ValidateGameRoot(candidate);
                result.GameCandidates.Add(new PathCandidate
                {
                    Path = Path.GetFullPath(candidate),
                    IsValid = validation.Valid,
                    Source = "Steam App ID 47810",
                    Evidence = string.Join("；", validation.Evidence)
                });
            }
            catch (Exception ex)
            {
                result.Warnings.Add($"解析 {manifest} 失败：{ex.Message}");
            }
        }

        foreach (var candidate in UserRootCandidates())
        {
            var validation = ValidateUserRoot(candidate);
            result.UserCandidates.Add(new PathCandidate
            {
                Path = Path.GetFullPath(candidate),
                IsValid = validation.Valid,
                Source = validation.Source,
                Evidence = string.Join("；", validation.Evidence)
            });
        }

        DeduplicateCandidates(result.GameCandidates);
        DeduplicateCandidates(result.UserCandidates);
        if (result.GameCandidates.Count(x => x.IsValid) == 1)
            result.GameCandidates.Single(x => x.IsValid).IsSelected = true;
        if (result.UserCandidates.Count(x => x.IsValid) == 1)
            result.UserCandidates.Single(x => x.IsValid).IsSelected = true;
        if (result.GameCandidates.Count(c => c.IsValid) > 1)
            result.Warnings.Add("检测到多个有效游戏目录，请手动确认，不能盲选最新目录。");
        if (result.UserCandidates.Count(c => c.IsValid) > 1)
            result.Warnings.Add("检测到多个有效用户目录（可能包含 OneDrive 重定向），请手动确认。");
        return result;
    }

    public (bool Valid, List<string> Evidence) ValidateGameRoot(string path)
    {
        var evidence = new List<string>();
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
            return (false, ["路径不是绝对路径。"]);
        if (!_dirExists(path)) return (false, ["目录不存在。"]);
        var exe = Path.Combine(path, "bin_ship", "DAOrigins.exe");
        var data = Path.Combine(path, "packages", "core", "data");
        var addins = Path.Combine(path, "Addins");
        var bin = Path.Combine(path, "bin_ship");
        if (_fileExists(exe)) evidence.Add("bin_ship/DAOrigins.exe");
        if (_dirExists(data)) evidence.Add("packages/core/data");
        if (_dirExists(addins)) evidence.Add("Addins");
        if (_dirExists(bin) && !_fileExists(exe)) evidence.Add("bin_ship 存在但缺少 DAOrigins.exe");
        var valid = _fileExists(exe) && (_dirExists(data) || _dirExists(addins));
        if (!_fileExists(exe)) evidence.Add("缺少 Steam 终极版主程序证据。");
        return (valid, evidence);
    }

    public (bool Valid, string Source, List<string> Evidence) ValidateUserRoot(string path)
    {
        var evidence = new List<string>();
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
            return (false, "手动", ["路径不是绝对路径。"]);
        if (!_dirExists(path)) return (false, "手动", ["目录不存在。"]);
        var settings = Path.Combine(path, "Settings", "AddIns.xml");
        var packages = Path.Combine(path, "packages");
        var chars = Path.Combine(path, "Characters");
        if (_fileExists(settings)) evidence.Add("Settings/AddIns.xml");
        if (_dirExists(packages)) evidence.Add("packages");
        if (_dirExists(chars)) evidence.Add("Characters");
        var valid = _fileExists(settings) || _dirExists(packages) || _dirExists(chars);
        if (!valid) evidence.Add("缺少 Settings/AddIns.xml、packages 或 Characters 证据。");
        return (valid, "Windows Documents / Known Folder", evidence);
    }

    public static bool ValidInstallDir(string s) =>
        !string.IsNullOrWhiteSpace(s) && s != "." && s != ".." && !s.EndsWith('.') &&
        s == s.Trim() && s.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;

    // Only collapse Valve's escaped separators. Regex.Unescape interprets \n, \t, etc.
    private static string Decode(string value) => value.Replace(@"\\", @"\");

    private static string ReadSteamText(string file)
    {
        using var input = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (input.Length > 8*1024*1024) throw new InvalidDataException("Steam 清单过大。");
        var data=new byte[(int)input.Length];
        input.ReadExactly(data);
        return Encoding.UTF8.GetString(data);
    }

    public static List<string> ParseLibraryFolders(string vdf)
    {
        var values = new List<string>();
        foreach (Match m in LibraryPathRegex().Matches(vdf))
        {
            var p = Decode(m.Groups[1].Value);
            if (!string.IsNullOrWhiteSpace(p) && Path.IsPathFullyQualified(p)) values.Add(p);
        }
        foreach (Match pair in KeyValueRegex().Matches(vdf))
        {
            var value = Decode(pair.Groups[2].Value);
            if (int.TryParse(pair.Groups[1].Value,out _) && Path.IsPathFullyQualified(value)) values.Add(value);
        }
        return values.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static Dictionary<string, string> ParseKeyValues(string vdf)
    {
        var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match m in KeyValueRegex().Matches(vdf))
        {
            var key = m.Groups[1].Value;
            var value = Decode(m.Groups[2].Value);
            dict[key] = value;
        }
        return dict;
    }

    private static IEnumerable<string> CommonSteamPaths()
    {
        foreach (var folder in new[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles })
        {
            var dir = Environment.GetFolderPath(folder);
            if (!string.IsNullOrEmpty(dir)) yield return Path.Combine(dir,"Steam");
        }
        foreach (var drive in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed))
        {
            yield return Path.Combine(drive.RootDirectory.FullName, "Steam");
            yield return Path.Combine(drive.RootDirectory.FullName, "SteamLibrary");
            yield return Path.Combine(drive.RootDirectory.FullName, "Games", "Steam");
        }
    }

    private static string? TryReadSteamRegistry()
    {
        string[] valueNames = ["SteamPath", "InstallPath"];
        (RegistryKey Root, string Path)[] locations =
        [
            (Registry.CurrentUser, @"Software\Valve\Steam"),
            (Registry.LocalMachine, @"SOFTWARE\WOW6432Node\Valve\Steam"),
            (Registry.LocalMachine, @"SOFTWARE\Valve\Steam")
        ];
        foreach (var (root, sub) in locations)
        {
            try
            {
                using var key = root.OpenSubKey(sub);
                foreach (var name in valueNames)
                {
                    if (key?.GetValue(name) is string raw && !string.IsNullOrWhiteSpace(raw))
                        return raw.Replace('/', '\\');
                }
            }
            catch { }
        }
        return null;
    }

    private static IEnumerable<string> UserRootCandidates()
    {
        var docs = KnownFolders.GetDocuments();
        if (!string.IsNullOrEmpty(docs))
            yield return Path.Combine(docs, "BioWare", "Dragon Age");
        foreach (var env in new[] { "OneDrive", "OneDriveConsumer", "OneDriveCommercial" })
        {
            var oneDrive = Environment.GetEnvironmentVariable(env);
            if (!string.IsNullOrWhiteSpace(oneDrive) && Path.IsPathFullyQualified(oneDrive) && oneDrive.IndexOfAny(Path.GetInvalidPathChars())<0)
                yield return Path.Combine(oneDrive, "Documents", "BioWare", "Dragon Age");
        }
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrEmpty(profile))
        {
            yield return Path.Combine(profile, "Documents", "BioWare", "Dragon Age");
            yield return Path.Combine(profile, "OneDrive", "Documents", "BioWare", "Dragon Age");
        }
    }

    private static List<string> DistinctExistingDirs(IEnumerable<string> candidates)
    {
        var result = new List<string>();
        foreach (var p in candidates.Where(p => !string.IsNullOrWhiteSpace(p)))
        {
            try
            {
                var expanded = Environment.ExpandEnvironmentVariables(p.Trim().Trim('"'));
                if(!Path.IsPathFullyQualified(expanded)) continue;
                var full = Path.GetFullPath(expanded);
                if (Directory.Exists(full) && !result.Contains(full, StringComparer.OrdinalIgnoreCase))
                    result.Add(full);
            }
            catch { }
        }
        return result;
    }

    private static void DeduplicateCandidates(List<PathCandidate> candidates)
    {
        var seen = new Dictionary<string, PathCandidate>(StringComparer.OrdinalIgnoreCase);
        for (var i = candidates.Count - 1; i >= 0; i--)
        {
            var c = candidates[i];
            var key = c.Path.TrimEnd('\\');
            if (seen.TryGetValue(key, out var existing))
            {
                if (!existing.IsValid && c.IsValid)
                {
                    candidates.Remove(existing);
                    seen[key] = c;
                }
                else
                {
                    candidates.RemoveAt(i);
                }
            }
            else seen[key] = c;
        }
        candidates.Sort((a, b) => b.IsValid.CompareTo(a.IsValid));
    }

    [GeneratedRegex(@"""path""\s+""((?:[^""\\]|\\.)*)""", RegexOptions.IgnoreCase)]
    private static partial Regex LibraryPathRegex();

    [GeneratedRegex(@"""([^""]+)""\s+""((?:[^""\\]|\\.)*)""")]
    private static partial Regex KeyValueRegex();
}

public static class KnownFolders
{
    private static readonly Guid Documents = new("FDD39AD0-238F-46AF-ADB4-6C85480369C7");

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int SHGetKnownFolderPath(
        [MarshalAs(UnmanagedType.LPStruct)] Guid rfid, uint dwFlags, IntPtr hToken,
        out IntPtr ppszPath);

    public static string GetDocuments()
    {
        var ptr = IntPtr.Zero;
        try
        {
            var hr = SHGetKnownFolderPath(Documents, 0, IntPtr.Zero, out ptr);
            if (hr != 0 || ptr == IntPtr.Zero) return "";
            return Marshal.PtrToStringUni(ptr) ?? "";
        }
        catch { return ""; }
        finally
        {
            if (ptr != IntPtr.Zero) Marshal.FreeCoTaskMem(ptr);
        }
    }
}
