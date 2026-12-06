using DaoModManager.Core.Models;
using DaoModManager.Core.Planning;
using DaoModManager.Core.Transactions;
using DaoModManager.Core.Util;

namespace DaoModManager.Core.Language;

public sealed class LanguageSwitchResult
{
    public DeploymentPlan? Plan { get; set; }
    public bool ManualRequired { get; set; }
    public string Message { get; set; } = "";
    public List<PlanBlocker> Blockers { get; set; } = new();
    public List<string> OldTransactionIds { get; set; } = new();
    public bool CanFallbackToBilingual { get; set; }
}

public sealed class LanguageService
{
    private readonly string _dataRoot;
    private readonly TransactionStore _store;

    public LanguageService(string dataRoot)
    {
        _dataRoot = dataRoot;
        _store = new TransactionStore(dataRoot);
    }

    public LanguageSwitchResult Prepare(AppProfile profile, InventorySnapshot inventory,
        SourcePackage? languageSource, LanguageMode target, bool confirmProtected = false,
        string? hybridOutputPath = null, string? hybridOutputSha = null)
    {
        var result = new LanguageSwitchResult();
        if (target == inventory.Language.Current && target == LanguageMode.KeepExisting &&
            !inventory.Language.UnknownOrMixed)
            return result;
        if (target == LanguageMode.KeepExisting)
        {
            result.Message = "保留当前语言；未生成写入计划。";
            return result;
        }
        if (target == LanguageMode.Tianmiao)
        {
            result.ManualRequired = true;
            result.Message =
                "天邈旧安装器没有经过验证的版本和完整写入清单。管理器只检测现有文件，不执行旧 EXE。" +
                "请按原发布说明手动安装/卸载；完成后重新扫描。";
            result.Blockers.Add(new PlanBlocker
            {
                Code = "TIANMIAO_MANUAL",
                Message = result.Message,
                CanOverride = false,
                Details = "天邈＋混合字体是独立实验配方，首版不作为兼容承诺。"
            });
            return result;
        }

        var profileKey = ProfileScope.ComputeKey(profile);
        var ownership = new OwnershipStore(_dataRoot, profileKey).LoadForProfile(profileKey);
        var unknown = inventory.Files.Where(f => f.Root == RootKind.User &&
            (Path.GetExtension(f.RelativePath).Equals(".tlk", StringComparison.OrdinalIgnoreCase) ||
             Path.GetExtension(f.RelativePath).Equals(".gfx", StringComparison.OrdinalIgnoreCase)) &&
            f.IsProtected && !f.IsManaged).ToList();
        if (unknown.Count > 0 && !confirmProtected)
        {
            result.Blockers.Add(new PlanBlocker
            {
                Code = "UNKNOWN_LANGUAGE_OWNERSHIP",
                Message = "发现未接管的汉化 TLK/GFX；默认保护现有文件，不能自动切换或删除。",
                Details = string.Join("；", unknown.Select(f => f.RelativePath).Take(8))
            });
            result.Message = "未知归属汉化需要先手动核对或以明确确认继续。";
            return result;
        }

        SelectionRequest selection = new()
        {
            LanguageMode = target,
            AllowProtectedOverride = confirmProtected,
            HybridFontOutputPath = hybridOutputPath,
            HybridFontOutputSha256 = hybridOutputSha
        };
        if (languageSource is not null)
        {
            var wantTianmiao = LanguageModeIds.TianmiaoComponentId(target);
            foreach (var comp in languageSource.Components.Where(c => c.IsLanguage))
                if (wantTianmiao is null || string.Equals(comp.ComponentId, wantTianmiao, StringComparison.OrdinalIgnoreCase))
                    selection.SelectedComponents.Add(comp.ComponentId);
        }
        var packages = languageSource is null ? new List<SourcePackage>() : new List<SourcePackage> { languageSource };
        var plan = new PlanBuilder().Build(profile, inventory, packages, selection);
        plan.Kind = "language-switch";
        plan.Title = "切换语言：" + LanguageModeIds.DisplayName(target);
        plan.Blockers.AddRange(result.Blockers);

        var cleanupBlockers = AddLanguageCleanup(profile, inventory, plan, target, result, confirmProtected);
        plan.Blockers.AddRange(cleanupBlockers);

        if (plan.FileOps.Count == 0 && plan.XmlFiles.All(x => !x.Changed) &&
            !plan.Blockers.Any(b => b.Code == "LANGUAGE_FILE_DRIFT"))
        {
            plan.Blockers.Add(new PlanBlocker
            {
                Code = "LANGUAGE_NO_CHANGES",
                Message = "所选语言没有可部署资源，也没有可停用的已知旧语言。"
            });
        }
        if (plan.Blockers.Count > 0)
            result.Blockers.AddRange(plan.Blockers.Where(b => !result.Blockers.Any(x => x.Code == b.Code &&
                x.Message == b.Message)));
        PlanFingerprint.Apply(plan, profile);
        result.Plan = plan;
        result.CanFallbackToBilingual = target == LanguageMode.ThreeDmHybrid;
        result.Message = plan.Blockers.Count == 0
            ? "语言切换计划已生成；旧语言与新语言在同一事务内互斥切换。"
            : "语言切换仍有阻塞项。";
        result.OldTransactionIds = result.OldTransactionIds.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return result;
    }

    /// <summary>
    /// Adds managed-old-language cleanup to an existing plan (used by normal language switch
    /// and by sharing-pack import). Unknown/unmanaged files are never silently removed.
    /// </summary>
    public List<PlanBlocker> AddLanguageCleanup(AppProfile profile, InventorySnapshot inventory,
        DeploymentPlan plan, LanguageMode target, LanguageSwitchResult result, bool confirmProtected)
    {
        var blockers = new List<PlanBlocker>();
        if (target == LanguageMode.KeepExisting || target == LanguageMode.Tianmiao)
            return blockers;
        var profileKey = ProfileScope.ComputeKey(profile);
        var ownership = new OwnershipStore(_dataRoot, profileKey).LoadForProfile(profileKey);
        var ownedLanguage = ownership.Where(o => o.ComponentIds.Any(IsLanguageComponent)).ToList();
        var newTargets = plan.FileOps.Select(o => (o.Root, Path: o.RelativePath.ToLowerInvariant()))
            .ToHashSet();
        foreach (var record in ownedLanguage)
        {
            if (!record.ComponentIds.Any(IsLanguageComponent)) continue;
            if (string.Equals(record.RelativePath, "Settings/AddIns.xml", StringComparison.OrdinalIgnoreCase))
                continue;
            if (newTargets.Contains((record.Root, record.RelativePath.ToLowerInvariant()))) continue;
            var root = record.Root == RootKind.User ? profile.UserRoot : profile.GameRoot;
            var filePath = Path.Combine(root, record.RelativePath.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(filePath)) continue;
            var current = Hashing.Sha256File(filePath);
            if (string.IsNullOrWhiteSpace(record.CurrentSha256) ||
                !string.Equals(record.CurrentSha256, current, StringComparison.OrdinalIgnoreCase))
            {
                var drift = new PlanBlocker
                {
                    Code = "LANGUAGE_FILE_DRIFT",
                    Message = "旧语言文件在预览生成前已被外部修改；保留新字节并暂停相关清理。",
                    RelativePath = record.RelativePath,
                    CanOverride = false,
                    Details = $"拥有权记录 {record.CurrentSha256 ?? "（空）"}；当前 {current}。"
                };
                blockers.Add(drift);
                plan.Notes.Add($"语言漂移：{record.RelativePath} 未改动，需人工核对。");
                continue;
            }
            if (record.BaselineSha256 is not null &&
                string.Equals(record.BaselineSha256, current, StringComparison.OrdinalIgnoreCase))
                continue;
            if (record.BaselineSha256 is not null &&
                !string.Equals(record.BaselineSha256, record.CurrentSha256, StringComparison.OrdinalIgnoreCase))
            {
                var backup = FindBackupFor(record);
                if (backup is null)
                {
                    blockers.Add(new PlanBlocker
                    {
                        Code = "LANGUAGE_BASELINE_UNAVAILABLE",
                        Message = "旧语言有安装前基线，但原始备份不可用；拒绝凭猜测删除。",
                        RelativePath = record.RelativePath
                    });
                    continue;
                }
                plan.FileOps.Add(new FileOperation
                {
                    OperationId = "lang-clean-" + Hashing.Sha256Text(record.RelativePath)[..10],
                    Root = record.Root,
                    RelativePath = record.RelativePath,
                    Action = FileAction.Replace,
                    BeforeSha256 = current,
                    AfterSha256 = record.BaselineSha256,
                    SourceId = "language-baseline",
                    SourcePath = backup,
                    SourceMember = null,
                    ComponentId = "language-cleanup",
                    Length = new FileInfo(backup).Length,
                    Note = "停用已知旧语言，恢复其安装前基线。"
                });
            }
            else
            {
                plan.FileOps.Add(new FileOperation
                {
                    OperationId = "lang-clean-" + Hashing.Sha256Text(record.RelativePath)[..10],
                    Root = record.Root,
                    RelativePath = record.RelativePath,
                    Action = FileAction.Remove,
                    BeforeSha256 = current,
                    AfterSha256 = null,
                    ComponentId = "language-cleanup",
                    Note = "停用管理器拥有的旧语言资源；不删除未接管的私人文件。"
                });
            }
            result.OldTransactionIds.AddRange(record.TransactionIds);
        }
        plan.FileOps = plan.FileOps
            .GroupBy(o => (o.Root, Path: o.RelativePath.ToLowerInvariant()))
            .Select(g => g.OrderBy(o => o.ComponentId == "language-cleanup" ? 0 : 1).First())
            .OrderBy(o => o.Root).ThenBy(o => o.RelativePath, StringComparer.OrdinalIgnoreCase).ToList();

        var changedOldPaths = plan.FileOps
            .Where(o => o.ComponentId == "language-cleanup")
            .Select(o => (o.Root, Path: o.RelativePath.ToLowerInvariant()))
            .ToHashSet();
        if (changedOldPaths.Count > 0)
        {
            var removeConflicts = plan.Conflicts.Where(c =>
            {
                if (c.Kind is not ("resource_content" or "same_copy" or "protected_resource")) return false;
                var installed = c.Candidates.Where(x => x.IsInstalled)
                    .Select(x => (RootKind.User, Path: x.Path.ToLowerInvariant())).ToList();
                return installed.Count > 0 && installed.All(x => changedOldPaths.Contains(x));
            }).ToList();
            foreach (var conflict in removeConflicts)
            {
                plan.Conflicts.Remove(conflict);
                plan.Blockers.RemoveAll(b => b.ConflictId == conflict.ConflictId);
            }
            if (removeConflicts.Count > 0)
                plan.Notes.Add("旧语言受同一事务停用；其同名资源不再视为未解决冲突。");
        }
        return blockers;
    }

    public void CleanupSupersededOwnership(IEnumerable<string> transactionIds, AppProfile profile)
    {
        var key = ProfileScope.ComputeKey(profile);
        var store = new OwnershipStore(_dataRoot, key);
        foreach (var id in transactionIds.Distinct(StringComparer.OrdinalIgnoreCase))
            store.RemoveTransaction(id, key);
    }

    public string BuildManualGuide(InventorySnapshot inventory)
    {
        var builder = new System.Text.StringBuilder();
        builder.AppendLine("天邈中文：首版仅检测与手动引导");
        builder.AppendLine("1. 先完整退出游戏，备份 Settings/AddIns.xml 与相关 override 目录。");
        builder.AppendLine("2. 按天邈原发布帖的卸载说明撤销旧 EXE 的改动；不要同时启用 3DM 双语。");
        builder.AppendLine("3. 本管理器不会运行旧 EXE，也不会依据目录名猜测删除文件。");
        builder.AppendLine("4. 冲突资源：" + (inventory.Language.CandidateFiles.Count == 0
            ? "未发现"
            : string.Join("、", inventory.Language.CandidateFiles.Take(12))));
        builder.AppendLine("5. 安装/卸载完成后重新扫描，并确认只存在一套完整汉化。");
        return builder.ToString();
    }

    private string? FindBackupFor(OwnershipRecord record)
    {
        foreach (var txId in record.TransactionIds.AsEnumerable().Reverse())
        {
            var tx = _store.Load(txId);
            if (tx is null) continue;
            var backup = tx.Backups.FirstOrDefault(b =>
                OwnershipStore.Key(b.Root, b.RelativePath) == OwnershipStore.Key(record.Root, record.RelativePath));
            if (backup?.BackupRelativePath is null) continue;
            var path = Path.Combine(_store.DirectoryFor(txId),
                backup.BackupRelativePath.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(path)) continue;
            if (record.BaselineSha256 is not null &&
                !string.Equals(Hashing.Sha256File(path), record.BaselineSha256, StringComparison.OrdinalIgnoreCase))
                continue;
            return path;
        }
        return null;
    }

    private static bool IsLanguageComponent(string component) =>
        component.Contains("3dm", StringComparison.OrdinalIgnoreCase) ||
        component.Contains("legacy-language", StringComparison.OrdinalIgnoreCase) ||
        component.Contains("language", StringComparison.OrdinalIgnoreCase) ||
        component.Contains("tianmiao", StringComparison.OrdinalIgnoreCase);
}
