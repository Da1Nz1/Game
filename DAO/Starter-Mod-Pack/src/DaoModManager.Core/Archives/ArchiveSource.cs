using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using DaoModManager.Core.Models;
using DaoModManager.Core.Security;
using DaoModManager.Core.Util;

namespace DaoModManager.Core.Archives;

public abstract class ArchiveSource : IDisposable
{
    public abstract SourceFormat Format { get; }
    public string SourcePath { get; protected set; } = "";
    public List<ArchiveMember> Members { get; } = new();
    public bool IsFolder => Format == SourceFormat.Folder;
    public virtual bool RequiresExtraction => Format is SourceFormat.SevenZip or SourceFormat.Rar;
    public abstract Stream OpenRead(string member);
    public abstract Task<string> EnsureExtractedAsync(string cacheRoot, IProgress<ProgressEvent>? progress,
        CancellationToken ct = default);
    public virtual bool IsTemporaryExtraction => false;
    public virtual string? ExtractionRoot { get; protected set; }
    public abstract void Dispose();

    protected static void ValidateMembers(IEnumerable<ArchiveMember> raw, long maxExtractedBytes)
    {
        var members = raw.Where(m => !m.IsDirectory).ToList();
        if (members.Count > SafePath.MaxArchiveFiles)
            throw new PathSafetyException("PATH_UNSAFE", $"归档文件数超过 {SafePath.MaxArchiveFiles}。");
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long total = 0;
        foreach (var m in members)
        {
            m.Path = SafePath.ValidateRelative(m.Path);
            if (m.IsSymlink)
                throw new PathSafetyException("PATH_UNSAFE", $"归档包含符号链接，拒绝解包：{m.Path}");
            if (m.Length < 0 || m.Length > SafePath.MaxSingleFileBytes)
                throw new PathSafetyException("PATH_UNSAFE", $"单个文件大小越界：{m.Path}");
            total += m.Length;
            if (total > maxExtractedBytes)
                throw new PathSafetyException("PATH_UNSAFE", "归档展开总量超过允许上限。");
            if (!seen.Add(m.Path))
                throw new PathSafetyException("PATH_UNSAFE", $"归档含大小写等价重复路径：{m.Path}");
        }
    }
}

public sealed class FolderArchiveSource : ArchiveSource
{
    public FolderArchiveSource(string root)
    {
        SourcePath = Path.GetFullPath(root);
        if (!Directory.Exists(SourcePath)) throw new DirectoryNotFoundException(SourcePath);
        SafePath.EnsureNoReparsePointsInTree(SourcePath);
        var files = Directory.EnumerateFiles(SourcePath, "*", new EnumerationOptions
        {
            RecurseSubdirectories = true,
            AttributesToSkip = 0,
            IgnoreInaccessible = false
        }).ToList();
        foreach (var file in files)
        {
            var rel = SafePath.RelativeToRoot(SourcePath, file);
            var info = new FileInfo(file);
            Members.Add(new ArchiveMember { Path = rel, Length = info.Length });
        }
        ValidateMembers(Members, SafePath.MaxExtractedBytes);
    }

    public override SourceFormat Format => SourceFormat.Folder;

    public override Stream OpenRead(string member)
    {
        var rel = SafePath.ValidateRelative(member);
        var path = SafePath.CombineUnderRoot(SourcePath, rel);
        SafePath.EnsureNoEscapingReparsePoint(SourcePath, path);
        return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024,
            FileOptions.SequentialScan);
    }

    public override Task<string> EnsureExtractedAsync(string cacheRoot, IProgress<ProgressEvent>? progress,
        CancellationToken ct = default) => Task.FromResult(SourcePath);

    public override void Dispose() { }
}

public sealed class ZipArchiveSource : ArchiveSource
{
    private readonly ZipArchive _archive;
    private readonly FileStream _stream;

    public ZipArchiveSource(string path)
    {
        SourcePath = Path.GetFullPath(path);
        _stream = new FileStream(SourcePath, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024,
            FileOptions.RandomAccess);
        _archive = new ZipArchive(_stream, ZipArchiveMode.Read, leaveOpen: true);
        var listed = new List<ArchiveMember>();
        foreach (var entry in _archive.Entries)
        {
            if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\')) continue;
            listed.Add(new ArchiveMember
            {
                Path = entry.FullName,
                Length = entry.Length,
                Crc32 = entry.Crc32.ToString("x8"),
                ExternalAttributes = (uint)entry.ExternalAttributes,
                IsSymlink = IsUnixSymlink(entry.ExternalAttributes)
            });
        }
        Members.AddRange(listed);
        ValidateMembers(Members, SafePath.MaxExtractedBytes);
        Format = Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".dazip" => SourceFormat.Dazip,
            ".override" => SourceFormat.LegacyOverride,
            _ => SourceFormat.Zip
        };
    }

    public override SourceFormat Format { get; }

    private static bool IsUnixSymlink(int attributes)
    {
        var mode = (attributes >> 16) & 0xFFFF;
        return (mode & 0xF000) == 0xA000;
    }

    public override Stream OpenRead(string member)
    {
        var rel = SafePath.ValidateRelative(member);
        var entry = _archive.GetEntry(rel)
                    ?? _archive.Entries.FirstOrDefault(e =>
                        string.Equals(e.FullName, rel, StringComparison.OrdinalIgnoreCase))
                    ?? throw new FileNotFoundException($"归档中找不到成员：{rel}");
        return entry.Open();
    }

    public override Task<string> EnsureExtractedAsync(string cacheRoot, IProgress<ProgressEvent>? progress,
        CancellationToken ct = default)
    {
        var root = Path.Combine(cacheRoot, "zip-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            long total = Members.Sum(m => m.Length);
            long done = 0;
            foreach (var member in Members)
            {
                ct.ThrowIfCancellationRequested();
                var dest = SafePath.CombineUnderRoot(root, member.Path);
                using var input = OpenRead(member.Path);
                var hash = Hashing.CopyAndHashAsync(input, dest, SafePath.MaxSingleFileBytes, progress,
                    "extract", done, total, ct).GetAwaiter().GetResult();
                done += member.Length;
                if (member.Length != new FileInfo(dest).Length)
                    throw new InvalidDataException($"解包后大小不符：{member.Path}");
            }
            SafePath.EnsureNoReparsePointsInTree(root);
            ExtractionRoot = root;
            return Task.FromResult(root);
        }
        catch
        {
            try { Directory.Delete(root, true); } catch { }
            throw;
        }
    }

    public override void Dispose()
    {
        _archive.Dispose();
        _stream.Dispose();
        if (ExtractionRoot is not null && Directory.Exists(ExtractionRoot))
        {
            try { Directory.Delete(ExtractionRoot, true); } catch { }
        }
    }
}

public sealed class SevenZipArchiveSource : ArchiveSource
{
    private readonly string _toolPath;
    private readonly SourceFormat _format;

    public SevenZipArchiveSource(string path, string toolPath, SourceFormat format)
    {
        SourcePath = Path.GetFullPath(path);
        _toolPath = Path.GetFullPath(toolPath);
        _format = format;
        if (!File.Exists(_toolPath)) throw new FileNotFoundException("7-Zip 适配器不存在。", _toolPath);
        if (!File.Exists(SourcePath)) throw new FileNotFoundException("压缩包不存在。", SourcePath);
        var listing = ListArchive();
        ValidateMembers(Members, SafePath.MaxExtractedBytes);
    }

    public override SourceFormat Format => _format;

    private string ListArchive()
    {
        var (code, stdout, stderr) = ProcessUtil.Run(_toolPath,
            ["l", "-slt", "-sccUTF-8", "-ba", SourcePath], timeout: TimeSpan.FromMinutes(10),
            maxOutputChars: 16_000_000);
        if (code != 0)
            throw new ArchiveToolException($"ARCHIVE_UNSUPPORTED",
                $"7-Zip 无法读取压缩包（返回码 {code}）。{FirstLine(stderr)}");
        var blocks = System.Text.RegularExpressions.Regex.Split(stdout.Trim(), @"\r?\n\r?\n");
        foreach (var block in blocks)
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var line in block.Split('\n'))
            {
                var idx = line.IndexOf(" = ", StringComparison.Ordinal);
                if (idx <= 0) continue;
                var key = line[..idx].Trim();
                var value = line[(idx + 3)..].TrimEnd('\r');
                map[key] = value;
            }
            if (!map.TryGetValue("Path", out var p) || string.IsNullOrWhiteSpace(p)) continue;
            if (!map.ContainsKey("Size")) continue;
            var attrs = map.GetValueOrDefault("Attributes", "");
            var isFolder = (map.TryGetValue("Folder", out var folder) && folder == "+") ||
                           attrs.Contains('D');
            if (isFolder) continue;
            var isSymlink = map.TryGetValue("Symbolic Link", out var sym) && sym == "+";
            if (attrs.Contains('l')) isSymlink = true;
            if (!long.TryParse(map["Size"], out var size))
                throw new InvalidDataException($"无法解析归档成员大小：{p}");
            Members.Add(new ArchiveMember
            {
                Path = p,
                Length = size,
                Crc32 = map.GetValueOrDefault("CRC"),
                IsSymlink = isSymlink
            });
        }
        if (Members.Count == 0 && !stdout.Contains("Path =", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("7-Zip 未列出任何文件。");
        return stdout;
    }

    private static string FirstLine(string s)
    {
        if (string.IsNullOrWhiteSpace(s)) return "";
        return s.Split('\n')[0].Trim();
    }

    public override Stream OpenRead(string member)
    {
        if (ExtractionRoot is null)
            throw new InvalidOperationException("7z/RAR 必须先解包到暂存目录再读取。");
        var path = SafePath.CombineUnderRoot(ExtractionRoot, member);
        SafePath.EnsureNoEscapingReparsePoint(ExtractionRoot, path);
        return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024,
            FileOptions.SequentialScan);
    }

    public override Task<string> EnsureExtractedAsync(string cacheRoot, IProgress<ProgressEvent>? progress,
        CancellationToken ct = default)
    {
        if (ExtractionRoot is not null) return Task.FromResult(ExtractionRoot);
        var root = Path.Combine(cacheRoot, "7z-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        progress?.Report(new ProgressEvent
        {
            Stage = "extract", Message = "正在用 7-Zip 解包到私有暂存目录…", Percent = 1,
            BytesTotal = Members.Sum(m => m.Length)
        });
        try
        {
        var (code, stdout, stderr) = ProcessUtil.Run(_toolPath,
            ["x", "-y", "-sccUTF-8", "-bd", "-bso1", "-bsp1", $"-o{root}", SourcePath],
            timeout: TimeSpan.FromMinutes(20), maxOutputChars: 512_000, ct: ct);
        if (code != 0)
        {
            try { Directory.Delete(root, true); } catch { }
            throw new ArchiveToolException("ARCHIVE_UNSUPPORTED",
                $"7-Zip 解包失败（返回码 {code}）。{FirstLine(stderr)}");
        }
        ct.ThrowIfCancellationRequested();
        SafePath.EnsureNoReparsePointsInTree(root);
        foreach (var m in Members)
        {
            var path = SafePath.CombineUnderRoot(root, m.Path);
            if (!File.Exists(path))
            {
                try { Directory.Delete(root, true); } catch { }
                throw new InvalidDataException($"7-Zip 解包缺少成员：{m.Path}");
            }
            var length = new FileInfo(path).Length;
            if (length != m.Length)
            {
                try { Directory.Delete(root, true); } catch { }
                throw new InvalidDataException($"解包后大小不符：{m.Path}");
            }
        }
        ExtractionRoot = root;
        progress?.Report(new ProgressEvent
        {
            Stage = "extract", Message = "解包完成", Percent = 100,
            BytesDone = Members.Sum(m => m.Length), BytesTotal = Members.Sum(m => m.Length)
        });
        return Task.FromResult(root);
        }
        catch
        {
            try { if (Directory.Exists(root)) Directory.Delete(root,true); } catch { }
            throw;
        }
    }

    public override void Dispose()
    {
        if (ExtractionRoot is not null && Directory.Exists(ExtractionRoot))
        {
            try { Directory.Delete(ExtractionRoot, true); } catch { }
        }
    }
}

public sealed class ArchiveToolException : Exception
{
    public string Code { get; }
    public ArchiveToolException(string code, string message) : base(message) => Code = code;
}

public static class ArchiveService
{
    public static SourceFormat DetectFormat(string path)
    {
        if (Directory.Exists(path)) return SourceFormat.Folder;
        if (!File.Exists(path)) throw new FileNotFoundException("源不存在。", path);
        var ext = Path.GetExtension(path).ToLowerInvariant();
        if (ext == ".dazip") return SourceFormat.Dazip;
        if (ext == ".override") return SourceFormat.LegacyOverride;
        if (ext == ".7z") return SourceFormat.SevenZip;
        if (ext == ".rar") return SourceFormat.Rar;
        if (ext == ".zip") return SourceFormat.Zip;
        using var fs = File.OpenRead(path);
        Span<byte> sig = stackalloc byte[8];
        var read = fs.Read(sig);
        if (read >= 4 && sig[0] == 0x50 && sig[1] == 0x4B)
            return ext == ".dazip" ? SourceFormat.Dazip : SourceFormat.Zip;
        if (read >= 6 && sig[..6].SequenceEqual(new byte[] { 0x37, 0x7A, 0xBC, 0xAF, 0x27, 0x1C }))
            return SourceFormat.SevenZip;
        if (read >= 8 && Encoding.ASCII.GetString(sig[..8]) == "Rar!\x1a\x07\x00" ||
            read >= 8 && sig[..8].SequenceEqual(new byte[] { 0x52, 0x61, 0x72, 0x21, 0x1A, 0x07, 0x01, 0x00 }))
            return SourceFormat.Rar;
        return SourceFormat.Unknown;
    }

    public static ArchiveSource Open(string path, string? sevenZipPath)
    {
        if (Directory.Exists(path)) return new FolderArchiveSource(path);
        var format = DetectFormat(path);
        switch (format)
        {
            case SourceFormat.Dazip:
            case SourceFormat.LegacyOverride:
            case SourceFormat.Zip:
            {
                try { return new ZipArchiveSource(path); }
                catch (InvalidDataException ex)
                {
                    throw new ArchiveToolException("ARCHIVE_UNSUPPORTED",
                        $"{Path.GetFileName(path)} 不是有效的 ZIP/DAZIP：{ex.Message}");
                }
            }
            case SourceFormat.SevenZip:
            case SourceFormat.Rar:
            {
                if (string.IsNullOrWhiteSpace(sevenZipPath) || !File.Exists(sevenZipPath))
                    throw new ArchiveToolException("ARCHIVE_UNSUPPORTED",
                        "读取 7z/RAR 需要 7-Zip。请在设置中选择 7z.exe；打包版通常已附带。");
                return new SevenZipArchiveSource(path, sevenZipPath, format);
            }
            default:
                throw new ArchiveToolException("ARCHIVE_UNSUPPORTED", "无法识别的归档格式。");
        }
    }

    public static async Task<Dictionary<string, (long Length, string Sha256)>> HashMembersAsync(
        ArchiveSource source, string cacheRoot, IProgress<ProgressEvent>? progress = null,
        CancellationToken ct = default)
    {
        if (source.RequiresExtraction)
            await source.EnsureExtractedAsync(cacheRoot, progress, ct).ConfigureAwait(false);
        var result = new Dictionary<string, (long, string)>(StringComparer.OrdinalIgnoreCase);
        long total = source.Members.Sum(m => m.Length);
        long done = 0;
        foreach (var member in source.Members)
        {
            ct.ThrowIfCancellationRequested();
            await using var stream = source.OpenRead(member.Path);
            var hash = await Hashing.Sha256StreamAsync(stream, member.Length, ct).ConfigureAwait(false);
            result[member.Path] = (member.Length, hash);
            done += member.Length;
            progress?.Report(new ProgressEvent
            {
                Stage = "hash",
                Message = member.Path,
                BytesDone = done,
                BytesTotal = total,
                Percent = total > 0 ? (int)Math.Min(99, done * 100 / total) : 0
            });
        }
        return result;
    }

    public static async Task CopyMemberToFileAsync(ArchiveSource source, string member, string destination,
        long expectedLength, string expectedSha256, string cacheRoot,
        IProgress<ProgressEvent>? progress, CancellationToken ct)
    {
        if (source.RequiresExtraction)
            await source.EnsureExtractedAsync(cacheRoot, progress, ct).ConfigureAwait(false);
        await using var input = source.OpenRead(member);
        var hash = await Hashing.CopyAndHashAsync(input, destination, expectedLength, progress,
            "stage", 0, expectedLength, ct).ConfigureAwait(false);
        if (!string.Equals(hash, expectedSha256, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException($"暂存文件哈希不符：{member}");
        if (new FileInfo(destination).Length != expectedLength)
            throw new InvalidDataException($"暂存文件大小不符：{member}");
    }
}
