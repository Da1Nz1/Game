using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using DaoModManager.Core.Models;

namespace DaoModManager.Core.Util;

public static class AppPaths
{
    public static string DefaultDataRoot =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "DragonAgeOriginsModManager");

    public static string SettingsFile(string dataRoot) => Path.Combine(dataRoot, "settings.json");
    public static string TransactionsRoot(string dataRoot) => Path.Combine(dataRoot, "transactions");
    public static string OwnershipFile(string dataRoot) => Path.Combine(dataRoot, "ownership.json");
    public static string DiagnosticsRoot(string dataRoot) => Path.Combine(dataRoot, "diagnostics");
    public static string LockFile(string dataRoot) => Path.Combine(dataRoot, "write.lock");
    public static string CacheRoot(string dataRoot) => Path.Combine(dataRoot, "cache");
    public static string LibraryRoot(string dataRoot) => Path.Combine(dataRoot, "library");
    public static string ProfileLibraryFile(string dataRoot, string profileKey) =>
        Path.Combine(LibraryRoot(dataRoot), "profile-" + profileKey[..Math.Min(24, profileKey.Length)] + ".json");

    public static void EnsureDataDirectories(string dataRoot)
    {
        Directory.CreateDirectory(dataRoot);
        Directory.CreateDirectory(TransactionsRoot(dataRoot));
        Directory.CreateDirectory(DiagnosticsRoot(dataRoot));
        Directory.CreateDirectory(CacheRoot(dataRoot));
        Directory.CreateDirectory(LibraryRoot(dataRoot));
    }

    private static string ProgramPath(Environment.SpecialFolder folder, string file)
    {
        var root = Environment.GetFolderPath(folder);
        return string.IsNullOrWhiteSpace(root) ? "" : Path.Combine(root, file);
    }

    public static string FindBundled7Zip()
    {
        var baseDir = AppContext.BaseDirectory;
        var candidates = new[]
        {
            Path.Combine(baseDir, "third_party", "7zip", "7z.exe"),
            Path.Combine(baseDir, "7zip", "7z.exe"),
            Path.Combine(baseDir, "7z.exe"),
            ProgramPath(Environment.SpecialFolder.ProgramFiles, @"7-Zip\7z.exe"),
            ProgramPath(Environment.SpecialFolder.ProgramFilesX86, @"7-Zip\7z.exe")
        };
        return candidates.FirstOrDefault(File.Exists) ?? "";
    }

    public static string FindSteamExe(string? steamPath)
    {
        var candidates = new List<string>();
        if (!string.IsNullOrWhiteSpace(steamPath))
            candidates.Add(Path.Combine(steamPath, "steam.exe"));
        candidates.Add(ProgramPath(Environment.SpecialFolder.ProgramFilesX86, @"Steam\steam.exe"));
        candidates.Add(ProgramPath(Environment.SpecialFolder.ProgramFiles, @"Steam\steam.exe"));
        return candidates.FirstOrDefault(File.Exists) ?? "";
    }
}

public static class FileSystemUtil
{
    public static void AtomicWriteAllBytes(string destination, byte[] bytes, bool backupExisting = false)
    {
        var dir = Path.GetDirectoryName(destination) ?? throw new InvalidOperationException("无目标目录。");
        Directory.CreateDirectory(dir);
        var temp = Path.Combine(dir, $".{Path.GetFileName(destination)}.{Guid.NewGuid():N}.tmp");
        using (var fs = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            fs.Write(bytes);
            fs.Flush(true);
        }
        try
        {
            if (File.Exists(destination))
                File.Replace(temp, destination, null, ignoreMetadataErrors: true);
            else
                File.Move(temp, destination);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    public static void AtomicWriteText(string destination, string text)
        => AtomicWriteAllBytes(destination, new System.Text.UTF8Encoding(false).GetBytes(text));

    public static void AtomicJson<T>(string destination, T value)
        => AtomicWriteText(destination, System.Text.Json.JsonSerializer.Serialize(value, JsonDefaults.CamelCase));

    public static T? ReadJson<T>(string path)
    {
        if (!File.Exists(path)) return default;
        try
        {
            var json = File.ReadAllText(path, System.Text.Encoding.UTF8);
            return JsonDefaults.Deserialize<T>(json);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"JSON 格式无效：{Path.GetFileName(path)}", ex);
        }
    }

    public static void CopyFileDurable(string source, string destination, bool overwrite)
    {
        var parent = Path.GetDirectoryName(destination)!;
        Directory.CreateDirectory(parent);
        var temp = destination + $".{Guid.NewGuid():N}.copy";
        using (var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read,
                   128 * 1024, FileOptions.SequentialScan))
        using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                   128 * 1024, FileOptions.WriteThrough))
        {
            input.CopyTo(output);
            output.Flush(true);
        }
        if (File.Exists(destination))
        {
            if (!overwrite) { File.Delete(temp); throw new IOException("目标已存在。"); }
            File.Replace(temp, destination, null, ignoreMetadataErrors: true);
        }
        else
        {
            File.Move(temp, destination);
        }
    }

    public static long GetAvailableFreeSpace(string path)
    {
        var full = Path.GetFullPath(path);
        var root = Path.GetPathRoot(full);
        if (string.IsNullOrEmpty(root)) return 0;
        try { return new DriveInfo(root).AvailableFreeSpace; }
        catch { return 0; }
    }

    public static string CanonicalVolume(string path)
    {
        var root = Path.GetPathRoot(Path.GetFullPath(path)) ?? "";
        return root.TrimEnd('\\').ToUpperInvariant() is { Length: > 0 } v ? v : root.ToUpperInvariant();
    }
}

public static class SecureXml
{
    public static XmlReaderSettings ReaderSettings(int maxChars = 8 * 1024 * 1024) => new()
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
        MaxCharactersInDocument = maxChars,
        MaxCharactersFromEntities = 1024,
        IgnoreComments = false,
        IgnoreWhitespace = false,
        CloseInput = true
    };

    public static XDocument Load(byte[] bytes)
    {
        using var ms = new MemoryStream(bytes, writable: false);
        using var reader = XmlReader.Create(ms, ReaderSettings());
        return XDocument.Load(reader, LoadOptions.PreserveWhitespace | LoadOptions.SetLineInfo);
    }

    public static XDocument Parse(string text)
    {
        using var sr = new StringReader(text);
        using var reader = XmlReader.Create(sr, ReaderSettings());
        return XDocument.Load(reader, LoadOptions.PreserveWhitespace | LoadOptions.SetLineInfo);
    }

    public static byte[] Serialize(XDocument doc, bool bom = false)
    {
        var settings = new XmlWriterSettings
        {
            Encoding = new System.Text.UTF8Encoding(bom),
            OmitXmlDeclaration = doc.Declaration is null,
            Indent = false,
            NewLineHandling = NewLineHandling.None,
            CloseOutput = true
        };
        using var ms = new MemoryStream();
        using (var writer = XmlWriter.Create(ms, settings))
            doc.Save(writer);
        return ms.ToArray();
    }
}

public static class Redaction
{
    public static string Redact(string text, AppProfile profile)
    {
        if (string.IsNullOrEmpty(text)) return text;
        var result = text;
        foreach (var path in new[] { profile.GameRoot, profile.UserRoot, profile.DataRoot,
                     Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) })
        {
            if (!string.IsNullOrWhiteSpace(path))
                result = result.Replace(path, "<本地路径>", StringComparison.OrdinalIgnoreCase);
        }
        var user = Environment.UserName;
        if (!string.IsNullOrWhiteSpace(user))
            result = result.Replace(user, "<用户名>", StringComparison.OrdinalIgnoreCase);
        foreach (var root in profile.ProtectedRelativeRoots)
            result = result.Replace(root, "<受保护路径>", StringComparison.OrdinalIgnoreCase);
        return MaskAbsolutePaths(result);
    }

    public static string MaskAbsolutePaths(string text) =>
        System.Text.RegularExpressions.Regex.Replace(MaskRoots(text),
            @"(?i)(?:characters[\\/]|[\w.+-]+@[\w.-]+\.\w+|(?:token|password|api_key)\s*=\s*)[^\r\n""<>]*", "<隐私>");

    private static string MaskRoots(string text) =>
        System.Text.RegularExpressions.Regex.Replace(text, @"(?i)(?:[a-z]:[\\/]|\\\\|//)[^\r\n""<>]*", "<本地路径>");
}

public static class ProcessUtil
{
    public static (int ExitCode, string StdOut, string StdErr) Run(
        string exe, IEnumerable<string> args, string? workingDir = null, TimeSpan? timeout = null,
        IReadOnlyDictionary<string, string?>? env = null, int maxOutputChars = 2_000_000, CancellationToken ct = default)
    {
        if (!File.Exists(exe)) throw new FileNotFoundException("找不到可执行程序。", exe);
        var psi = new ProcessStartInfo
        {
            FileName = exe,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8,
            StandardErrorEncoding = System.Text.Encoding.UTF8,
            WorkingDirectory = workingDir ?? Path.GetDirectoryName(exe) ?? Environment.CurrentDirectory
        };
        foreach (var a in args) psi.ArgumentList.Add(a);
        if (env is not null)
            foreach (var kv in env) psi.Environment[kv.Key] = kv.Value;
        ct.ThrowIfCancellationRequested();
        using var p = Process.Start(psi) ?? throw new InvalidOperationException("无法启动进程。");
        using var cancel = ct.Register(() =>
        {
            try { if (!p.HasExited) p.Kill(entireProcessTree: true); }
            catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { }
        });
        var stdoutTask = p.StandardOutput.ReadToEndAsync();
        var stderrTask = p.StandardError.ReadToEndAsync();
        var wait = timeout ?? TimeSpan.FromMinutes(10);
        if (!p.WaitForExit((int)Math.Min(int.MaxValue, wait.TotalMilliseconds)))
        {
            try { p.Kill(entireProcessTree: true); } catch { }
            throw new TimeoutException($"进程超过 {wait.TotalMinutes:0.#} 分钟未结束。");
        }
        p.WaitForExit();
        var stdout = stdoutTask.GetAwaiter().GetResult();
        var stderr = stderrTask.GetAwaiter().GetResult();
        ct.ThrowIfCancellationRequested();
        if (stdout.Length > maxOutputChars) stdout = stdout[..maxOutputChars];
        if (stderr.Length > maxOutputChars) stderr = stderr[..maxOutputChars];
        return (p.ExitCode, stdout, stderr);
    }
}

public interface IGameProcessProbe
{
    bool IsGameRunning();
}

public sealed class WindowsGameProcessProbe : IGameProcessProbe
{
    public bool IsGameRunning()
    {
        foreach (var p in Process.GetProcesses())
        {
            try
            {
                if (string.Equals(p.ProcessName, "DAOrigins", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(p.ProcessName, "daorigins", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            catch { }
            finally { p.Dispose(); }
        }
        return false;
    }
}
