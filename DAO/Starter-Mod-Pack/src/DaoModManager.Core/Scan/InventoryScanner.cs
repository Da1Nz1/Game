using System.Text;
using System.Text.RegularExpressions;
using DaoModManager.Core.AddIns;
using DaoModManager.Core.Detection;
using DaoModManager.Core.Models;
using DaoModManager.Core.Transactions;
using DaoModManager.Core.Util;

namespace DaoModManager.Core.Scan;

public sealed partial class InventoryScanner
{
    private static readonly HashSet<string> LanguageExtensions =
        new(StringComparer.OrdinalIgnoreCase) { ".tlk", ".gfx" };

    private readonly OwnershipStore _ownership;
    private readonly IProgress<ProgressEvent>? _progress;

    public InventoryScanner(string dataRoot, IProgress<ProgressEvent>? progress = null)
    {
        _ownership = new OwnershipStore(dataRoot);
        _progress = progress;
    }

    public InventorySnapshot Scan(AppProfile profile, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(profile.GameRoot) || !Directory.Exists(profile.GameRoot))
            throw new DirectoryNotFoundException("游戏目录无效。");
        if (string.IsNullOrWhiteSpace(profile.UserRoot) || !Directory.Exists(profile.UserRoot))
            throw new DirectoryNotFoundException("用户数据目录无效。");
        var profileKey = ProfileScope.ComputeKey(profile);
        var snapshot = new InventorySnapshot
        {
            Profile = profile,
            ProfileKey = profileKey,
            ScannedUtc = DateTime.UtcNow
        };
        var allOwnership = _ownership.Load();
        var legacy = allOwnership.Where(o => string.IsNullOrWhiteSpace(o.ProfileKey)).ToList();
        snapshot.LegacyOwnershipCount = legacy.Count;
        if (legacy.Count > 0)
            snapshot.Warnings.Add($"发现 {legacy.Count} 条 1.0.0 无根拥有权记录，未用于当前配置；需人工核对，不能按相对路径猜测归属。");
        var ownership = allOwnership.Where(o =>
            string.Equals(o.ProfileKey, profileKey, StringComparison.OrdinalIgnoreCase)).ToList();
        var ownedKeys = ownership
            .SelectMany(o => o.XmlKeys.Select(k => (Key: k, Record: o)))
            .ToDictionary(x => x.Key, x => x.Record, StringComparer.OrdinalIgnoreCase);

        var addInsPath = Path.Combine(profile.UserRoot, "Settings", "AddIns.xml");
        AddInDocument? doc = null;
        if (File.Exists(addInsPath))
        {
            snapshot.AddInsRawPath = addInsPath;
            snapshot.AddInsSha256 = Hashing.Sha256File(addInsPath);
            try
            {
                doc = AddInDocument.Load(addInsPath);
                foreach (var entry in doc.Entries)
                {
                    entry.IsManaged = ownedKeys.ContainsKey(XmlKey(entry.Key));
                    if (entry.IsManaged)
                    {
                        var rec = ownedKeys[XmlKey(entry.Key)];
                        entry.ManagerComponentId = rec.ComponentIds.FirstOrDefault();
                    }
                    snapshot.AddIns.Add(entry);
                }
                snapshot.Warnings.AddRange(doc.Warnings);
            }
            catch (Exception ex)
            {
                snapshot.Warnings.Add($"AddIns.xml 解析失败，只读展示原始文件：{ex.Message}");
            }
        }
        else
        {
            snapshot.Warnings.Add("未找到 Settings/AddIns.xml；首次安装事务可创建正确根，但不会在扫描时创建。");
        }

        var logLoaded = ReadEnabledAddInLogs(profile.UserRoot, snapshot.Warnings);
        foreach (var entry in snapshot.AddIns)
        {
            entry.SeenEnabledInLog = logLoaded.Contains(entry.Key.Uid);
            var userDir = FindChildDirectory(Path.Combine(profile.UserRoot, "AddIns"), entry.Key.Uid);
            var gameDir = FindChildDirectory(Path.Combine(profile.GameRoot, "Addins"), entry.Key.Uid);
            entry.FilesPresent = (userDir is not null && Directory.EnumerateFiles(userDir, "*",
                SearchOption.AllDirectories).Any()) ||
                (gameDir is not null && Directory.EnumerateFiles(gameDir, "*", SearchOption.AllDirectories).Any());
            entry.IsOfficialDlc = IsOfficialAddIn(entry.Key, profile.GameRoot);
            entry.Status = BuildAddInStatus(entry);
            if (entry.IsOfficialDlc)
            {
                snapshot.ProtectedRelativePaths.Add($"GAME/Addins/{entry.Key.Uid}");
            }
        }

        ScanUserFiles(profile, snapshot, ownership, profileKey, ct);
        ScanGameSentinels(profile, snapshot, ct);
        snapshot.Laf = PeInspector.Inspect(Path.Combine(profile.GameRoot, "bin_ship", "DAOrigins.exe"));
        snapshot.Dafix = InspectDafix(profile.GameRoot);
        DetectResourceCollisions(snapshot);
        snapshot.Language = DetectLanguage(profile, snapshot, ownership);
        BuildInstalledMods(snapshot, ownership);
        snapshot.ProtectedResourceNames = snapshot.Files
            .Where(f => f.IsProtected && LanguageExtensions.Contains(Path.GetExtension(f.RelativePath)))
            .Select(f => Path.GetFileName(f.RelativePath))
            .Concat(profile.ProtectedResourceNames)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        snapshot.ProtectedRelativePaths.AddRange(new[]
        {
            "GAME/bin_ship/DAOrigins.exe", "GAME/Addins", "USER/Characters"
        });
        snapshot.ProtectedRelativePaths = snapshot.ProtectedRelativePaths
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return snapshot;
    }

    private void ScanUserFiles(AppProfile profile, InventorySnapshot snapshot,
        List<OwnershipRecord> ownership, string profileKey, CancellationToken ct)
    {
        var roots = new[] { "AddIns", "packages", "modules" };
        var files = new List<string>();
        foreach (var relRoot in roots)
        {
            var root = Path.Combine(profile.UserRoot, relRoot);
            if (!Directory.Exists(root)) continue;
            try
            {
                files.AddRange(Directory.EnumerateFiles(root, "*", new EnumerationOptions
                {
                    RecurseSubdirectories = true,
                    AttributesToSkip = FileAttributes.ReparsePoint,
                    IgnoreInaccessible = false,
                    ReturnSpecialDirectories = false
                }));
            }
            catch (Exception ex)
            {
                snapshot.Warnings.Add($"扫描 USER/{relRoot} 失败：{ex.Message}");
            }
        }
        var owned = ownership.ToDictionary(o => OwnershipStore.Key(profileKey, o.Root, o.RelativePath),
            o => o, StringComparer.OrdinalIgnoreCase);
        long done = 0;
        long total = files.Count;
        foreach (var file in files)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var rel = SafeRelative(profile.UserRoot, file);
                var info = new FileInfo(file);
                if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
                {
                    snapshot.Warnings.Add($"跳过重解析点文件：{rel}");
                    continue;
                }
                var sha = Hashing.Sha256File(file);
                owned.TryGetValue(OwnershipStore.Key(profileKey, RootKind.User, rel), out var record);
                var protectedFile = IsProtectedUserFile(rel, record, profile);
                snapshot.Files.Add(new InventoryFile
                {
                    Root = RootKind.User,
                    RelativePath = rel,
                    Length = info.Length,
                    Sha256 = sha,
                    IsProtected = protectedFile,
                    IsManaged = record is not null,
                    OwnerComponentId = record?.ComponentIds.FirstOrDefault(),
                    OwnedComponentIds = record?.ComponentIds.ToList() ?? new List<string>(),
                    OwnedTransactionIds = record?.TransactionIds.ToList() ?? new List<string>(),
                    LastWriteUtc = info.LastWriteTimeUtc
                });
                if (protectedFile)
                {
                    snapshot.ProtectedRelativePaths.Add("USER/" + rel);
                    if (LanguageExtensions.Contains(Path.GetExtension(rel)))
                        snapshot.ProtectedResourceNames.Add(Path.GetFileName(rel));
                }
            }
            catch (Exception ex)
            {
                snapshot.Warnings.Add($"读取文件失败：{Path.GetFileName(file)}：{ex.Message}");
            }
            done++;
            if (done % 8 == 0 || done == total)
            {
                _progress?.Report(new ProgressEvent
                {
                    Stage = "scan",
                    Message = "盘点用户资源",
                    BytesDone = done,
                    BytesTotal = total,
                    Percent = total > 0 ? (int)Math.Min(99, done * 100 / total) : 0
                });
            }
        }

        var settings = Path.Combine(profile.UserRoot, "Settings", "AddIns.xml");
        if (File.Exists(settings) && snapshot.Files.All(f =>
                !string.Equals(f.RelativePath, "Settings/AddIns.xml", StringComparison.OrdinalIgnoreCase)))
        {
            // Settings is protected but kept out of ordinary resource lists.
        }
    }

    private static bool IsProtectedUserFile(string rel, OwnershipRecord? record, AppProfile profile)
    {
        if (record is not null) return false;
        var normalized = rel.Replace('\\', '/');
        if (normalized.Contains("/私人汉化/", StringComparison.OrdinalIgnoreCase) ||
            normalized.StartsWith("私人汉化/", StringComparison.OrdinalIgnoreCase) ||
            normalized.Contains("汉化", StringComparison.OrdinalIgnoreCase) ||
            normalized.Contains("天邈", StringComparison.OrdinalIgnoreCase) ||
            normalized.Contains("tianmiao", StringComparison.OrdinalIgnoreCase))
            return true;
        if (profile.ProtectedResourceNames.Contains(Path.GetFileName(normalized), StringComparer.OrdinalIgnoreCase))
            return true;
        return LanguageExtensions.Contains(Path.GetExtension(normalized)) &&
               normalized.Contains("/override/", StringComparison.OrdinalIgnoreCase);
    }

    private static void ScanGameSentinels(AppProfile profile, InventorySnapshot snapshot, CancellationToken ct)
    {
        var exe = Path.Combine(profile.GameRoot, "bin_ship", "DAOrigins.exe");
        if (File.Exists(exe))
        {
            snapshot.Files.Add(new InventoryFile
            {
                Root = RootKind.Game,
                RelativePath = "bin_ship/DAOrigins.exe",
                Length = new FileInfo(exe).Length,
                Sha256 = Hashing.Sha256File(exe),
                IsProtected = true,
                IsOfficial = true,
                LastWriteUtc = File.GetLastWriteTimeUtc(exe)
            });
        }
        var officialAddins = Path.Combine(profile.GameRoot, "Addins");
        if (Directory.Exists(officialAddins))
        {
            foreach (var dir in Directory.EnumerateDirectories(officialAddins))
            {
                ct.ThrowIfCancellationRequested();
                var uid = Path.GetFileName(dir);
                if (!uid.StartsWith("DAO_PRC_", StringComparison.OrdinalIgnoreCase)) continue;
                var marker = Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)
                    .OrderBy(p => p, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
                if (marker is null) continue;
                var rel = "Addins/" + uid + "/" + Path.GetFileName(marker);
                snapshot.Files.Add(new InventoryFile
                {
                    Root = RootKind.Game,
                    RelativePath = rel,
                    Length = new FileInfo(marker).Length,
                    Sha256 = Hashing.Sha256File(marker),
                    IsProtected = true,
                    IsOfficial = true,
                    LastWriteUtc = File.GetLastWriteTimeUtc(marker)
                });
            }
        }
    }

    private static DafixStatus InspectDafix(string gameRoot)
    {
        var bin = Path.Combine(gameRoot, "bin_ship");
        var paths = new[] { "DAFix.asi", "dinput8.dll", "DAFix.ini" }
            .ToDictionary(n => n, n => Path.Combine(bin, n), StringComparer.OrdinalIgnoreCase);
        var log = Path.Combine(bin, "DAFix.log");
        var status = new DafixStatus
        {
            AsiPresent = File.Exists(paths["DAFix.asi"]),
            DinputPresent = File.Exists(paths["dinput8.dll"]),
            IniPresent = File.Exists(paths["DAFix.ini"]),
            LogPresent = File.Exists(log)
        };
        foreach (var kv in paths.Where(kv => File.Exists(kv.Value)))
            status.Files.Add(kv.Key);
        if (File.Exists(log))
        {
            try
            {
                var text = File.ReadAllText(log, Encoding.UTF8);
                var m = Regex.Match(text, @"DAFix\s+v?([0-9]+(?:\.[0-9]+)+)",
                    RegexOptions.IgnoreCase);
                if (m.Success) status.VersionFromLog = m.Groups[1].Value;
                status.HistoricalLoaded = text.Contains("loaded", StringComparison.OrdinalIgnoreCase);
                status.Files.Add("DAFix.log");
            }
            catch { }
        }
        status.Status = status.AsiPresent && status.IniPresent && status.DinputPresent
            ? "installed"
            : status.HistoricalLoaded
                ? "historical_loaded"
                : status.AsiPresent ? "partial" : "not-found";
        var evidence = new List<string>();
        if (status.AsiPresent) evidence.Add("DAFix.asi 存在");
        if (status.DinputPresent) evidence.Add("dinput8.dll 存在（归属需确认）");
        if (status.IniPresent) evidence.Add("DAFix.ini 存在");
        if (status.HistoricalLoaded) evidence.Add($"日志曾加载{(status.VersionFromLog is null ? "" : " v" + status.VersionFromLog)}");
        status.Evidence = evidence.Count == 0 ? "未发现 DAFix 文件或日志。" : string.Join("；", evidence);
        return status;
    }

    private static LanguageStatus DetectLanguage(AppProfile profile, InventorySnapshot snapshot,
        List<OwnershipRecord> ownership)
    {
        var status = new LanguageStatus();
        var languageFiles = snapshot.Files.Where(f => f.Root == RootKind.User &&
            LanguageExtensions.Contains(Path.GetExtension(f.RelativePath))).ToList();
        status.CandidateFiles = languageFiles.Select(f => f.RelativePath).Take(50).ToList();
        var managed3dm = ownership.Any(o => o.ComponentIds.Any(c =>
            c.Contains("3dm-bilingual", StringComparison.OrdinalIgnoreCase)));
        var managedLegacy = ownership.Any(o => o.ComponentIds.Any(c =>
            c.Contains("legacy-language", StringComparison.OrdinalIgnoreCase)));
        var has3dm = languageFiles.Any(f => f.RelativePath.Contains("3DM/Language", StringComparison.OrdinalIgnoreCase));
        var hasTmBilingual = languageFiles.Any(f => f.RelativePath.Contains("override/Tianmiao105_Bilingual/", StringComparison.OrdinalIgnoreCase));
        var hasTmFont = languageFiles.Any(f => f.RelativePath.Contains("override/Tianmiao105_Font/", StringComparison.OrdinalIgnoreCase));
        var managedTianmiao = ownership.Any(o => o.ComponentIds.Any(c =>
            c.StartsWith("tianmiao-", StringComparison.OrdinalIgnoreCase)));
        var completeSets = (has3dm ? 1 : 0) + (hasTmBilingual ? 1 : 0) + (hasTmFont ? 1 : 0);
        if (completeSets > 1)
        {
            status.UnknownOrMixed = true;
            status.Current = has3dm ? LanguageMode.ThreeDmBilingual
                : hasTmBilingual ? LanguageMode.TianmiaoBilingual : LanguageMode.TianmiaoFont;
            status.DisplayName = "同时存在多套汉化（需要只留一套）";
            status.Managed = (has3dm ? managed3dm : true) && ((!hasTmBilingual && !hasTmFont) || managedTianmiao);
            status.Evidence.Add("override 里同时有 " + string.Join("、", new[]
            {
                has3dm ? "3DM" : null, hasTmBilingual ? "Tianmiao105_Bilingual" : null,
                hasTmFont ? "Tianmiao105_Font" : null
            }.Where(x => x is not null)) + "；游戏只会用到其中一套，请在“语言”里选定一种。");
        }
        else if (hasTmBilingual || hasTmFont)
        {
            status.Current = hasTmBilingual ? LanguageMode.TianmiaoBilingual : LanguageMode.TianmiaoFont;
            status.DisplayName = LanguageModeIds.DisplayName(status.Current);
            status.Managed = managedTianmiao;
            status.Evidence.Add("发现 override/" + (hasTmBilingual ? "Tianmiao105_Bilingual" : "Tianmiao105_Font") + " 下的天邈1.05 语言资源。");
        }
        else if (has3dm)
        {
            status.Current = LanguageMode.ThreeDmBilingual;
            status.DisplayName = "3DM 中英双语";
            status.Managed = managed3dm;
            status.Evidence.Add("发现 override/3DM/Language 下的语言资源。");
        }
        else if (managedLegacy)
        {
            status.Current = LanguageMode.KeepExisting;
            status.DisplayName = "已知旧语言样本基线";
            status.Managed = true;
            status.Evidence.Add("管理器拥有权记录标明旧语言测试配方。");
        }
        else if (languageFiles.Count > 0)
        {
            status.UnknownOrMixed = true;
            status.Current = LanguageMode.KeepExisting;
            status.DisplayName = "未知汉化 / 保留当前";
            status.Evidence.Add("发现未接管的 TLK/GFX；默认保护，不自动删除或混装。");
        }
        else
        {
            status.DisplayName = "未发现汉化 / 保留当前";
            status.Evidence.Add("未发现 override 下的 TLK/GFX 语言资源。");
        }
        status.ManualTianmiao = snapshot.Files.Any(f =>
            f.RelativePath.Contains("天邈", StringComparison.OrdinalIgnoreCase) ||
            f.RelativePath.Contains("tianmiao", StringComparison.OrdinalIgnoreCase));
        status.Collisions = BuildNameCollisions(languageFiles.Select(f =>
            (f.RelativePath, f.Sha256 ?? "", RootKind.User)).ToList(), "language");
        return status;
    }

    private static void DetectResourceCollisions(InventorySnapshot snapshot)
    {
        var groups = snapshot.Files
            .Where(f => f.Sha256 is not null && f.Root == RootKind.User &&
                        !Planning.AddInText.IsAddInText(f.RelativePath))
            .GroupBy(f => Path.GetFileName(f.RelativePath), StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1);
        foreach (var group in groups)
        {
            var distinct = group.Select(f => f.Sha256).Distinct(StringComparer.OrdinalIgnoreCase).Count();
            if (distinct <= 1) continue;
            var conflict = new PlanConflict
            {
                ConflictId = "inv-" + Hashing.Sha256Text(group.Key)[..10],
                Kind = "resource_content",
                Scope = "USER",
                ResourceKey = group.Key,
                PriorityKnown = false,
                PriorityEvidence = "这些文件已在磁盘上且位于不同子目录；附件没有给出该 Steam 版本的确定读取顺序。",
                Blocking = false,
                Message = $"现有资源同名异内容：{group.Key}（读取优先级未知）。",
                Candidates = group.Select(f => new ConflictCandidate
                {
                    Path = f.RelativePath,
                    Sha256 = f.Sha256 ?? "",
                    IsInstalled = true,
                    Length = f.Length
                }).ToList()
            };
            snapshot.ResourceCollisions.Add(conflict);
        }
    }

    private static List<PlanConflict> BuildNameCollisions(
        List<(string Path, string Sha, RootKind Root)> files, string scope)
    {
        return files.GroupBy(f => Path.GetFileName(f.Path), StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Select(f => f.Sha).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1)
            .Select(g => new PlanConflict
            {
                ConflictId = scope + "-" + Hashing.Sha256Text(g.Key)[..8],
                Kind = "resource_content",
                Scope = scope,
                ResourceKey = g.Key,
                PriorityKnown = false,
                PriorityEvidence = "无法从文件名或目录名证明实际加载顺序。",
                Candidates = g.Select(f => new ConflictCandidate
                {
                    Path = f.Path, Sha256 = f.Sha, IsInstalled = true
                }).ToList(),
                Blocking = false,
                Message = $"同名异内容：{g.Key}"
            }).ToList();
    }

    private static bool OwnedFileExists(OwnershipRecord r)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(r.RootPath)) return true;
            return File.Exists(Path.Combine(r.RootPath, r.RelativePath.Replace('/', Path.DirectorySeparatorChar)));
        }
        catch { return true; }
    }

    private static void BuildInstalledMods(InventorySnapshot snapshot, List<OwnershipRecord> ownership)
    {
        var staleComponents = 0;
        var fileMap = snapshot.Files.GroupBy(x => OwnershipStore.Key(x.Root, x.RelativePath))
            .ToDictionary(g => g.Key, g => g.First());
        // Registration metadata is shared, never count it as a deployed component file.
        ownership = ownership.Where(r => !r.RelativePath.Equals("Settings/AddIns.xml", StringComparison.OrdinalIgnoreCase)
            && !r.ComponentIds.Contains("language-cleanup")).ToList();
        foreach (var group in snapshot.AddIns.GroupBy(a => a.Key.Uid, StringComparer.OrdinalIgnoreCase))
        {
            var first = group.First();
            var anyPresent = group.Any(g => g.FilesPresent);
            var allMissing = group.All(g => !g.FilesPresent);
            var managed = group.Any(g => g.IsManaged);
            snapshot.Mods.Add(new InstalledModView
            {
                ModId = "addin-" + group.Key.ToLowerInvariant(),
                DisplayName = first.Name.Length > 0 ? first.Name : group.Key,
                Kind = "AddIn 注册",
                Enabled = group.Any(g => g.Enabled),
                FilesMissing = allMissing,
                Managed = managed,
                Manual = !managed,
                IsOfficial = group.Any(g => g.IsOfficialDlc),
                Status = allMissing ? "文件缺失" : group.Any(g => g.Enabled) ? "已启用" : "已停用",
                AddInKeys = group.Select(g => g.Key).ToList(),
                Detail = group.Select(g => $"{g.Key.ExtendedModuleUid}: {(g.Enabled ? "启用" : "关闭")}")
                    .Aggregate((a, b) => a + "；" + b)
            });
        }
        var topDirs = snapshot.Files
            .Where(f => f.RelativePath.StartsWith("packages/core/override/", StringComparison.OrdinalIgnoreCase))
            .Select(f => f.RelativePath["packages/core/override/".Length..].Split('/')[0])
            .Distinct(StringComparer.OrdinalIgnoreCase);
        foreach (var dir in topDirs)
        {
            var inDir = snapshot.Files.Where(f =>
                f.RelativePath.StartsWith("packages/core/override/" + dir + "/",
                    StringComparison.OrdinalIgnoreCase)).ToList();
            if (inDir.Count == 0) continue;
            if (snapshot.AddIns.Any(a => string.Equals(a.Key.Uid, dir, StringComparison.OrdinalIgnoreCase)))
                continue;
            var managed = inDir.Any(f => f.IsManaged);
            if (managed) continue;
            if (snapshot.Mods.Any(m => string.Equals(m.DisplayName, dir, StringComparison.OrdinalIgnoreCase)))
                continue;
            snapshot.Mods.Add(new InstalledModView
            {
                ModId = "manual-" + Hashing.Sha256Text(dir)[..10],
                DisplayName = dir,
                Kind = "手工 override",
                Enabled = true,
                FilesMissing = false,
                Manual = true,
                Managed = false,
                Status = inDir.Any(f => f.IsProtected) ? "已保护 / 手工安装" : "手工安装 / 仅发现",
                RelativePaths = inDir.Select(f => f.RelativePath).ToList()
            });
        }
        foreach (var component in ownership.SelectMany(o => o.ComponentIds).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var records = ownership.Where(o => o.ComponentIds.Contains(component, StringComparer.OrdinalIgnoreCase)).ToList();
            if (records.Count == 0) continue;
            // 玩家手动还原游戏（删掉了文件）后，管理器的旧记录不应再显示为“已安装”。
            var present = records.Where(OwnedFileExists).ToList();
            if (present.Count == 0)
            {
                staleComponents++;
                continue;
            }
            var missing = records.Count - present.Count;
            var changed = present.Count(r =>
            {
                if (fileMap.TryGetValue(OwnershipStore.Key(r.Root, r.RelativePath), out var file))
                    return !string.Equals(file.Sha256, r.CurrentSha256, StringComparison.OrdinalIgnoreCase);
                if (r.Root != RootKind.Game || string.IsNullOrWhiteSpace(r.RootPath)) return true;
                try
                {
                    var path = Path.Combine(r.RootPath, r.RelativePath);
                    return !string.Equals(Hashing.Sha256File(path), r.CurrentSha256, StringComparison.OrdinalIgnoreCase);
                }
                catch (IOException) { return true; }
                catch (UnauthorizedAccessException) { return true; }
            });
            var registered = snapshot.Mods.FirstOrDefault(m => m.AddInKeys.Any(k =>
                string.Equals(component, "dazip-" + DaoModManager.Core.Sources.SourceInspector.SanitizeId(k.Uid),
                    StringComparison.OrdinalIgnoreCase)));
            if (registered is not null)
            {
                registered.MissingCount = missing;
                registered.FilesMissing |= missing > 0;
                registered.ChangedCount = changed;
            }
            records = present;
            if (snapshot.Mods.Any(m => m.ModId == "managed-" + component.ToLowerInvariant())) continue;
            snapshot.Mods.Add(new InstalledModView
            {
                ModId = "managed-" + component.ToLowerInvariant(),
                DisplayName = component,
                Kind = "管理器部署",
                Enabled = true,
                Managed = true,
                MissingCount = missing,
                FilesMissing = missing > 0,
                ChangedCount = changed,
                Status = missing > 0 ? "未完整安装" : changed > 0 ? "文件已变更" : "已部署覆盖",
                RelativePaths = records.Select(r => r.RelativePath).ToList()
            });
        }
        if (staleComponents > 0)
            snapshot.Warnings.Add($"有 {staleComponents} 个组件的安装记录对应文件已不在（可能已手动还原游戏），已不再显示为已安装。");
    }

    private static HashSet<string> ReadEnabledAddInLogs(string userRoot, List<string> warnings)
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var logs = Path.Combine(userRoot, "Logs");
        if (!Directory.Exists(logs)) return result;
        foreach (var log in Directory.EnumerateFiles(logs, "*.log", SearchOption.TopDirectoryOnly))
        {
            try
            {
                using var reader = new StreamReader(log, detectEncodingFromByteOrderMarks: true);
                var text = reader.ReadToEnd();
                foreach (Match m in EnabledAddInRegex().Matches(text))
                    result.Add(m.Groups[1].Value.Trim());
            }
            catch (Exception ex)
            {
                warnings.Add($"读取日志 {Path.GetFileName(log)} 失败：{ex.Message}");
            }
        }
        return result;
    }

    private static string? FindChildDirectory(string parent, string name)
    {
        if (!Directory.Exists(parent)) return null;
        return Directory.EnumerateDirectories(parent).FirstOrDefault(d =>
            string.Equals(Path.GetFileName(d), name, StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsOfficialAddIn(AddInKey key, string gameRoot)
    {
        if (string.IsNullOrEmpty(key.Uid)) return false;
        if (key.Uid.StartsWith("DAO_PRC", StringComparison.OrdinalIgnoreCase)) return true;
        var dir = FindChildDirectory(Path.Combine(gameRoot, "Addins"), key.Uid);
        return dir is not null;
    }

    private static string BuildAddInStatus(AddInEntry entry)
    {
        if (entry.IsOfficialDlc) return "官方 DLC（保留）";
        if (!entry.FilesPresent) return "文件缺失";
        var state = entry.Enabled ? "已启用" : "已停用";
        if (entry.SeenEnabledInLog) state += " · 日志曾加载";
        return entry.IsManaged ? state + " · 管理器接管" : state + " · 手工安装";
    }

    public static string XmlKey(AddInKey key) =>
        key.Uid.ToUpperInvariant() + "\u001F" + key.ExtendedModuleUid.ToUpperInvariant();

    private static string SafeRelative(string root, string file)
    {
        var rel = Path.GetRelativePath(root, file).Replace('\\', '/');
        return Security.SafePath.ValidateRelative(rel);
    }

    [GeneratedRegex(@"Enabled AddIn:\s*([^\.\r\n]+)", RegexOptions.IgnoreCase)]
    private static partial Regex EnabledAddInRegex();
}
