using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using DaoModManager.Core.Models;

namespace DaoModManager.Core.Util;

public static class Hashing
{
    public const string AlgorithmVersion = "sha256-v1";

    public static string Sha256File(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            bufferSize: 128 * 1024, FileOptions.SequentialScan);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    public static async Task<string> Sha256FileAsync(string path, CancellationToken ct = default)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            bufferSize: 128 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        var hash = await SHA256.HashDataAsync(stream, ct).ConfigureAwait(false);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    public static string Sha256Bytes(ReadOnlySpan<byte> bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    public static string Sha256Text(string value) =>
        Sha256Bytes(Encoding.UTF8.GetBytes(value));

    public static string Sha256Stream(Stream stream, long? expectedLength = null)
    {
        using var sha = SHA256.Create();
        var buffer = new byte[128 * 1024];
        int read;
        long total = 0;
        while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
        {
            total += read;
            if (expectedLength.HasValue && total > expectedLength.Value)
                throw new InvalidDataException("数据超过声明长度。");
            sha.TransformBlock(buffer, 0, read, null, 0);
        }
        sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
        return Convert.ToHexString(sha.Hash!).ToLowerInvariant();
    }

    public static async Task<string> Sha256StreamAsync(Stream stream, long? maxLength = null,
        CancellationToken ct = default)
    {
        using var sha = SHA256.Create();
        var buffer = new byte[128 * 1024];
        int read;
        long total = 0;
        while ((read = await stream.ReadAsync(buffer.AsMemory(0, buffer.Length), ct).ConfigureAwait(false)) > 0)
        {
            total += read;
            if (maxLength.HasValue && total > maxLength.Value)
                throw new InvalidDataException("数据超过声明长度。");
            sha.TransformBlock(buffer, 0, read, null, 0);
        }
        sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
        return Convert.ToHexString(sha.Hash!).ToLowerInvariant();
    }

    public static async Task<string> CopyAndHashAsync(Stream source, string destination, long maxBytes,
        IProgress<ProgressEvent>? progress = null, string stage = "copy", long alreadyBytes = 0,
        long totalBytes = 0, CancellationToken ct = default)
    {
        var parent = Path.GetDirectoryName(destination);
        if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
        using var sha = SHA256.Create();
        await using (var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write,
                         FileShare.None, 128 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan))
        {
            var buffer = new byte[128 * 1024];
            long total = 0;
            int read;
            while ((read = await source.ReadAsync(buffer.AsMemory(0, buffer.Length), ct).ConfigureAwait(false)) > 0)
            {
                total += read;
                if (total > maxBytes)
                    throw new InvalidDataException("解包数据超过允许的大小上限。");
                sha.TransformBlock(buffer, 0, read, null, 0);
                await output.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                progress?.Report(new ProgressEvent
                {
                    Stage = stage,
                    Message = Path.GetFileName(destination),
                    BytesDone = alreadyBytes + total,
                    BytesTotal = totalBytes,
                    Percent = totalBytes > 0 ? (int)Math.Min(99, (alreadyBytes + total) * 100 / totalBytes) : 0
                });
            }
            await output.FlushAsync(ct).ConfigureAwait(false);
            sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
        }
        var hex = Convert.ToHexString(sha.Hash!).ToLowerInvariant();
        // Flush the directory entry by closing the handle; callers verify by re-reading.
        return hex;
    }

    public static string FolderManifestHash(string folder, IEnumerable<string> relativePaths)
    {
        using var sha = SHA256.Create();
        foreach (var rel in relativePaths.Select(NormalizeForManifest).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
        {
            var bytes = Encoding.UTF8.GetBytes(rel + "\0" + Sha256File(Path.Combine(folder,
                rel.Replace('/', Path.DirectorySeparatorChar))) + "\n");
            sha.TransformBlock(bytes, 0, bytes.Length, null, 0);
        }
        sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
        return Convert.ToHexString(sha.Hash!).ToLowerInvariant();
    }

    private static string NormalizeForManifest(string path) => path.Replace('\\', '/');

    public static bool IsHexSha256(string? value) =>
        value is { Length: 64 } && value.All(c => (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') ||
                                                    (c >= 'A' && c <= 'F'));
}

public static class JsonDefaults
{
    public static readonly JsonSerializerOptions CamelCase = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    public static readonly JsonSerializerOptions Compact = new(CamelCase)
    {
        WriteIndented = false
    };

    public static string Serialize<T>(T value, bool compact = false) =>
        JsonSerializer.Serialize(value, compact ? Compact : CamelCase);

    public static T? Deserialize<T>(string json) =>
        JsonSerializer.Deserialize<T>(json, CamelCase);

    public static T? Deserialize<T>(ReadOnlySpan<byte> json) =>
        JsonSerializer.Deserialize<T>(json, CamelCase);
}
