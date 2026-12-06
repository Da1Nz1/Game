using DaoModManager.Core.Models;
using DaoModManager.Core.Util;

namespace DaoModManager.Core.Transactions;

public sealed class OwnershipStore
{
    private readonly string _path;
    private readonly object _gate = new();
    private readonly string _profileKey;

    public OwnershipStore(string dataRoot, string? profileKey = null)
    {
        _path = AppPaths.OwnershipFile(dataRoot);
        _profileKey = profileKey ?? "";
    }

    public static string ProfileKey(AppProfile profile) => ProfileScope.ComputeKey(profile);

    public static string Key(RootKind root, string relative) =>
        root.ToString().ToLowerInvariant() + "|" + relative.Replace('\\', '/').ToLowerInvariant();

    public static string Key(string? profileKey, RootKind root, string relative) =>
        (profileKey ?? "") + "|" + Key(root, relative);

    public static string Key(OwnershipRecord record) =>
        Key(record.ProfileKey, record.Root, record.RelativePath);

    /// <summary>All records, including legacy/unscoped entries. UI must not use this to
    /// infer ownership for the current profile.</summary>
    public List<OwnershipRecord> Load()
    {
        lock (_gate)
        {
            if (!File.Exists(_path)) return new List<OwnershipRecord>();
            try
            {
                return FileSystemUtil.ReadJson<List<OwnershipRecord>>(_path) ?? new List<OwnershipRecord>();
            }
            catch (Exception ex)
            {
                throw new InvalidDataException("拥有权记录损坏；为避免误删，写入已阻止。", ex);
            }
        }
    }

    public List<OwnershipRecord> LoadForProfile(string? profileKey = null)
    {
        var key = profileKey ?? _profileKey;
        if (string.IsNullOrWhiteSpace(key)) return new List<OwnershipRecord>();
        return Load().Where(r => string.Equals(r.ProfileKey, key, StringComparison.OrdinalIgnoreCase)).ToList();
    }

    public List<OwnershipRecord> LoadLegacyUnscoped() =>
        Load().Where(r => string.IsNullOrWhiteSpace(r.ProfileKey)).ToList();

    public OwnershipRecord? Find(RootKind root, string relative) =>
        FindFor(_profileKey, root, relative);

    public OwnershipRecord? FindFor(string profileKey, RootKind root, string relative)
    {
        var key = Key(profileKey, root, relative);
        return Load().FirstOrDefault(r => Key(r) == key);
    }

    public bool IsClaimedByOther(OwnershipRecord candidate, string transactionId)
    {
        var key = Key(candidate);
        return Load().Any(r => Key(r) == key &&
                               r.TransactionIds.Any(t =>
                                   !string.Equals(t, transactionId, StringComparison.OrdinalIgnoreCase)));
    }

    public void UpsertAtomic(IEnumerable<OwnershipRecord> updates)
    {
        lock (_gate)
        {
            var all = Load();
            foreach (var update in updates)
            {
                if (string.IsNullOrWhiteSpace(update.ProfileKey) && !string.IsNullOrWhiteSpace(_profileKey))
                    update.ProfileKey = _profileKey;
                if (string.IsNullOrWhiteSpace(update.ProfileKey))
                    throw new InvalidOperationException("拒绝写入无本机根作用域的拥有权记录。");
                var key = Key(update);
                all.RemoveAll(r => Key(r) == key);
                all.Add(update);
            }
            Save(all);
        }
    }

    public void ReplaceWithSnapshot(string profileKey, IEnumerable<OwnershipSnapshotEntry> snapshots)
    {
        lock (_gate)
        {
            var all = Load();
            foreach (var snapshot in snapshots)
            {
                var key = Key(profileKey, snapshot.Root, snapshot.RelativePath);
                all.RemoveAll(r => Key(r) == key);
                if (snapshot.Record is not null)
                {
                    var clone = Clone(snapshot.Record);
                    clone.ProfileKey = profileKey;
                    all.Add(clone);
                }
            }
            Save(all);
        }
    }

    public List<OwnershipSnapshotEntry> Capture(string profileKey,
        IEnumerable<(RootKind Root, string RelativePath)> targets)
    {
        var records = Load().Where(r =>
            string.Equals(r.ProfileKey, profileKey, StringComparison.OrdinalIgnoreCase)).ToList();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<OwnershipSnapshotEntry>();
        foreach (var target in targets)
        {
            var key = Key(profileKey, target.Root, target.RelativePath);
            if (!seen.Add(key)) continue;
            var record = records.FirstOrDefault(r => Key(r) == key);
            result.Add(new OwnershipSnapshotEntry
            {
                Root = target.Root,
                RelativePath = target.RelativePath.Replace('\\', '/'),
                Record = record is null ? null : Clone(record)
            });
        }
        return result;
    }

    public void RemoveTransaction(string transactionId, string? profileKey = null)
    {
        lock (_gate)
        {
            var key = profileKey ?? _profileKey;
            var all = Load();
            var affected = all.Where(r => string.IsNullOrWhiteSpace(key) ||
                                          string.Equals(r.ProfileKey, key, StringComparison.OrdinalIgnoreCase))
                .ToList();
            foreach (var record in affected)
            {
                record.TransactionIds.RemoveAll(t =>
                    string.Equals(t, transactionId, StringComparison.OrdinalIgnoreCase));
            }
            all.RemoveAll(r => (string.IsNullOrWhiteSpace(key) ||
                                string.Equals(r.ProfileKey, key, StringComparison.OrdinalIgnoreCase)) &&
                               r.TransactionIds.Count == 0 && r.ComponentIds.Count == 0 &&
                               r.XmlKeys.Count == 0);
            Save(all);
        }
    }

    public void Save(List<OwnershipRecord> records)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        FileSystemUtil.AtomicJson(_path, records);
    }

    public static OwnershipRecord Clone(OwnershipRecord r) => new()
    {
        ProfileKey = r.ProfileKey,
        RootPath = r.RootPath,
        Root = r.Root,
        RelativePath = r.RelativePath,
        BaselineSha256 = r.BaselineSha256,
        CurrentSha256 = r.CurrentSha256,
        Preexisting = r.Preexisting,
        ComponentIds = r.ComponentIds.ToList(),
        TransactionIds = r.TransactionIds.ToList(),
        XmlKeys = r.XmlKeys.ToList(),
        BackupReference = r.BackupReference,
        UpdatedUtc = r.UpdatedUtc
    };
}
