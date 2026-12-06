using System.Text;
using DaoModManager.Core.Models;
using DaoModManager.Core.Util;

namespace DaoModManager.Core.Transactions;

public sealed class TransactionStore
{
    private readonly string _dataRoot;
    public string Root => AppPaths.TransactionsRoot(_dataRoot);

    public TransactionStore(string dataRoot)
    {
        _dataRoot = dataRoot;
        Directory.CreateDirectory(Root);
    }

    public string DirectoryFor(string txId) =>
        Path.Combine(Root, SafeId(txId));

    public string JournalPath(string txId) =>
        Path.Combine(DirectoryFor(txId), "transaction.json");

    public string BackupRoot(string txId) =>
        Path.Combine(DirectoryFor(txId), "backups");

    public string StagingRoot(string txId) =>
        Path.Combine(DirectoryFor(txId), "staging");

    public void Save(TransactionRecord record)
    {
        var dir = DirectoryFor(record.TransactionId);
        Directory.CreateDirectory(dir);
        record.UpdatedUtc = DateTime.UtcNow;
        FileSystemUtil.AtomicJson(JournalPath(record.TransactionId), record);
    }

    /// <summary>
    /// Append-only, fsync'd per-operation intent/outcome log. The full transaction JSON
    /// is only rewritten at phase boundaries. Recovery is hash-driven, so a crash between
    /// a target rename and the outcome line is covered by the durable intent plus current
    /// file hashes.
    /// </summary>
    public void AppendOperation(string transactionId, TransactionOperationLog entry)
    {
        var dir = DirectoryFor(transactionId);
        Directory.CreateDirectory(dir);
        var line = System.Text.Json.JsonSerializer.Serialize(entry, JsonDefaults.Compact) + "\n";
        var bytes = Encoding.UTF8.GetBytes(line);
        using var stream = new FileStream(Path.Combine(dir, "operations.jsonl"), FileMode.Append,
            FileAccess.Write, FileShare.Read, 16 * 1024, FileOptions.WriteThrough);
        stream.Write(bytes);
        stream.Flush(true);
    }

    public List<TransactionOperationLog> LoadOperationLog(string transactionId)
    {
        var path = Path.Combine(DirectoryFor(transactionId), "operations.jsonl");
        if (!File.Exists(path)) return new List<TransactionOperationLog>();
        var result = new List<TransactionOperationLog>();
        foreach (var line in File.ReadLines(path, Encoding.UTF8))
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            try
            {
                var entry = JsonDefaults.Deserialize<TransactionOperationLog>(line);
                if (entry is not null) result.Add(entry);
            }
            catch { }
        }
        return result;
    }


    public TransactionRecord? Load(string txId)
    {
        var path = JournalPath(txId);
        if (!File.Exists(path)) return null;
        return FileSystemUtil.ReadJson<TransactionRecord>(path);
    }

    public List<TransactionRecord> LoadAll()
    {
        var result = new List<TransactionRecord>();
        if (!Directory.Exists(Root)) return result;
        foreach (var dir in Directory.EnumerateDirectories(Root))
        {
            var file = Path.Combine(dir, "transaction.json");
            if (!File.Exists(file)) continue;
            try
            {
                var tx = FileSystemUtil.ReadJson<TransactionRecord>(file);
                if (tx is not null) result.Add(tx);
            }
            catch { }
        }
        return result.OrderByDescending(t => t.CreatedUtc).ToList();
    }

    public static string SafeId(string id)
    {
        var chars = id.Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '-').ToArray();
        var s = new string(chars);
        return s.Length > 80 ? s[..80] : s;
    }
}

public sealed class WriteLock : IDisposable
{
    private readonly FileStream _stream;
    public string Path { get; }
    private WriteLock(string path, FileStream stream) { Path = path; _stream = stream; }

    public static WriteLock Acquire(string dataRoot, TimeSpan? timeout = null)
    {
        Directory.CreateDirectory(dataRoot);
        var path = AppPaths.LockFile(dataRoot);
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.Zero);
        while (true)
        {
            try
            {
                var fs = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None,
                    4096, FileOptions.WriteThrough);
                fs.SetLength(0);
                var text = Encoding.UTF8.GetBytes($"pid={Environment.ProcessId};utc={DateTime.UtcNow:O}");
                fs.Write(text);
                fs.Flush(true);
                return new WriteLock(path, fs);
            }
            catch (IOException) when (DateTime.UtcNow < deadline)
            {
                Thread.Sleep(200);
            }
            catch (IOException ex)
            {
                throw new WriteLockException("WRITE_LOCKED",
                    "同一数据目录已有另一写入事务；扫描仍可用，请等待或关闭另一实例。", ex);
            }
        }
    }

    public void Dispose()
    {
        try { _stream.Dispose(); } catch { }
    }
}

public sealed class WriteLockException : Exception
{
    public string Code { get; }
    public WriteLockException(string code, string message, Exception? inner = null) : base(message, inner)
        => Code = code;
}

public interface IDiskSpaceProbe
{
    long GetAvailableFreeSpace(string volumeRoot);
}

public sealed class WindowsDiskSpaceProbe : IDiskSpaceProbe
{
    public long GetAvailableFreeSpace(string volumeRoot) => FileSystemUtil.GetAvailableFreeSpace(volumeRoot);
}

public static class CrashInjector
{
    public static void Hit(string name)
    {
        var target = Environment.GetEnvironmentVariable("DAOMM_CRASH_AT");
        if (string.IsNullOrWhiteSpace(target)) return;
        if (!target.Split(',', ';').Any(t => string.Equals(t.Trim(), name, StringComparison.OrdinalIgnoreCase)))
            return;
        try
        {
            var marker = Environment.GetEnvironmentVariable("DAOMM_CRASH_MARKER");
            if (!string.IsNullOrWhiteSpace(marker))
                File.AppendAllText(marker, $"CRASH {name} {DateTime.UtcNow:O} pid={Environment.ProcessId}\n");
        }
        catch { }
        try { System.Diagnostics.Process.GetCurrentProcess().Kill(); } catch { }
        Environment.FailFast("DAOMM_CRASH_AT=" + name);
    }
}
