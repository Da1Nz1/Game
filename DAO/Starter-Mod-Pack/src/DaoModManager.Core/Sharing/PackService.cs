using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using DaoModManager.Core.Language;
using DaoModManager.Core.Models;
using DaoModManager.Core.Planning;
using DaoModManager.Core.Security;
using DaoModManager.Core.Sources;
using DaoModManager.Core.Util;

namespace DaoModManager.Core.Sharing;

public sealed partial class PackService
{
    private readonly string _dataRoot;
    private readonly string? _archiveToolPath;
    private readonly string? _downloadDirectory;

    public PackService(string dataRoot, string? archiveToolPath, string? downloadDirectory = null)
    {
        _dataRoot = dataRoot;
        _archiveToolPath = archiveToolPath;
        _downloadDirectory = downloadDirectory;
    }

    public PackDocument LoadAndValidate(string packRoot, out List<string> warnings)
    {
        warnings = new List<string>();
        if (!Directory.Exists(packRoot)) throw new DirectoryNotFoundException("分享包目录不存在。");
        var path = Path.Combine(packRoot, "pack.json");
        if (!File.Exists(path)) throw new FileNotFoundException("分享包根目录缺少 pack.json。", path);
        if (new FileInfo(path).Length > 2 * 1024 * 1024)
            throw new InvalidDataException("pack.json 超过 2 MiB。");
        PackDocument? pack;
        try
        {
            pack = JsonSerializer.Deserialize<PackDocument>(File.ReadAllText(path, Encoding.UTF8),
                JsonDefaults.CamelCase);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("pack.json 不是合法 JSON。", ex);
        }
        if (pack is null) throw new InvalidDataException("pack.json 为空。");
        if (pack.SchemaVersion is not (1 or 2))
            throw new InvalidDataException($"不支持的 pack schemaVersion：{pack.SchemaVersion}。");
        if (string.IsNullOrWhiteSpace(pack.PackId)) throw new InvalidDataException("缺少 packId。");
        if (pack.Game is null || pack.Game.AppId != 47810)
            throw new InvalidDataException("不是 DAO Steam App ID 47810。");
        if (pack.Distribution is not ("manifest-only" or "offline"))
            throw new InvalidDataException($"未知发行形式：{pack.Distribution}。");
        if (pack.Sources.Count == 0) throw new InvalidDataException("sources 为空。");
        var sourceIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var source in pack.Sources)
        {
            if (string.IsNullOrWhiteSpace(source.SourceId) || !sourceIds.Add(source.SourceId))
                throw new InvalidDataException("sourceId 为空或重复。");
            if (!Hashing.IsHexSha256(source.Sha256))
                throw new InvalidDataException($"源 {source.SourceId} 的 SHA-256 无效。");
            if (string.IsNullOrWhiteSpace(source.FileName) || SafePath.LooksAbsolute(source.FileName))
                throw new InvalidDataException($"源 {source.SourceId} 的 fileName 不得是绝对路径。");
            if (source.Availability is not ("embedded" or "user-supplied"))
                throw new InvalidDataException($"源 {source.SourceId} 的 availability 无效。");
            if (source.Availability == "embedded")
            {
                if (string.IsNullOrWhiteSpace(source.PayloadPath))
                    throw new InvalidDataException($"离线内置源 {source.SourceId} 缺少 payloadPath。");
                var safePayload = SafePath.ValidateRelative(source.PayloadPath);
                if (!string.Equals(safePayload, source.PayloadPath.Replace('\\', '/'),
                        StringComparison.Ordinal))
                    throw new InvalidDataException("payloadPath 必须使用可移植的相对路径。");
            }
        }
        if (pack.SchemaVersion == 1)
        {
            warnings.Add("读取版本 1 配置；缺省语言组按 keep-existing 处理，组件从源自动补全。");
            if (pack.Components.Count == 0)
            {
                pack.Components = pack.Sources.Select(s => new PackComponent
                {
                    ComponentId = s.SourceId,
                    SourceId = s.SourceId,
                    DisplayName = s.FileName,
                    RecipeId = "generic-tree",
                    DefaultSelected = true,
                    Optional = true
                }).ToList();
            }
        }
        else if (pack.Components.Count == 0)
            throw new InvalidDataException("schemaVersion 2 必须包含 components。");
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var c in pack.Components)
        {
            if (string.IsNullOrWhiteSpace(c.ComponentId) || !ids.Add(c.ComponentId))
                throw new InvalidDataException("componentId 为空或重复。");
            if (c.SourceId is not null && !sourceIds.Contains(c.SourceId))
                throw new InvalidDataException($"组件 {c.ComponentId} 引用了不存在的 sourceId。");
            if (string.IsNullOrWhiteSpace(c.RecipeId))
                throw new InvalidDataException($"组件 {c.ComponentId} 缺少 recipeId。");
        }
        foreach (var c in pack.Components)
            foreach (var req in c.Requires)
                if (!ids.Contains(req))
                    throw new InvalidDataException($"组件 {c.ComponentId} 的依赖不存在：{req}");
        DetectDependencyCycles(pack.Components);
        if (!pack.LanguageGroup.Exclusive)
            warnings.Add("语言组声明为非独占；管理器仍按首版规则只允许一种完整语言。");
        if (pack.LanguageGroup.Options.Count > 0)
        {
            var langs = pack.LanguageGroup.Options.Select(o => o.Id).ToList();
            if (langs.Distinct(StringComparer.OrdinalIgnoreCase).Count() != langs.Count)
                throw new InvalidDataException("语言选项重复。");
            foreach (var option in pack.LanguageGroup.Options)
                foreach (var component in option.Components)
                    if (!ids.Contains(component))
                        throw new InvalidDataException($"语言选项 {option.Id} 引用了不存在组件：{component}");
        }
        else
        {
            pack.LanguageGroup = DefaultLanguageGroup();
        }
        return pack;
    }

    public PackImportResult Import(string packRoot, AppProfile profile, InventorySnapshot inventory,
        IEnumerable<string>? additionalSearchRoots = null, IReadOnlyDictionary<string, string>? explicitSources = null,
        IReadOnlySet<string>? selectedComponents = null, string? languageModeOverride = null,
        IReadOnlyDictionary<string, string>? conflictOverrides = null,
        bool allowProtectedOverride = false, bool dafixConsent = false,
        bool allowDafixLoaderReplacement = false,
        string? hybridOutputPath = null, string? hybridOutputSha256 = null)
    {
        var result = new PackImportResult { PackRoot = Path.GetFullPath(packRoot) };
        PackDocument pack;
        try
        {
            pack = LoadAndValidate(result.PackRoot, out var warnings);
            result.Warnings.AddRange(warnings);
        }
        catch (Exception ex)
        {
            result.Errors.Add(ex.Message);
            return result;
        }
        result.Pack = pack;
        var selected = selectedComponents is null
            ? new HashSet<string>(pack.Components.Where(c => c.DefaultSelected).Select(c => c.ComponentId),
                StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>(selectedComponents, StringComparer.OrdinalIgnoreCase);
        foreach (var c in pack.Components.Where(c => !c.Optional)) selected.Add(c.ComponentId);
        var languageMode = languageModeOverride ?? pack.LanguageGroup.Default ?? "keep-existing";
        {
            // 语言是互斥的：先去掉其他语言选项的组件（包括“已安装”自动带进来的旧语言），
            // 再加入所选语言的组件。旧语言的文件由下面的语言清理在同一事务里停用。
            var option = pack.LanguageGroup.Options.FirstOrDefault(o =>
                string.Equals(o.Id, languageMode, StringComparison.OrdinalIgnoreCase));
            var chosen = new HashSet<string>(option?.Components ?? [], StringComparer.OrdinalIgnoreCase);
            if (!string.Equals(languageMode, "keep-existing", StringComparison.OrdinalIgnoreCase))
                foreach (var other in pack.LanguageGroup.Options)
                    foreach (var c in other.Components)
                        if (!chosen.Contains(c)) selected.Remove(c);
            foreach (var c in chosen) selected.Add(c);
        }
        // 二选一的组件同时被选中时（旧配置，或两个都已手动装过）只保留列表里的第一个。
        foreach (var group in pack.Components
                     .Where(c => !string.IsNullOrWhiteSpace(c.ExclusiveGroup) && selected.Contains(c.ComponentId))
                     .GroupBy(c => c.ExclusiveGroup!, StringComparer.OrdinalIgnoreCase))
        {
            foreach (var extra in group.Skip(1))
            {
                selected.Remove(extra.ComponentId);
                result.Warnings.Add($"“{group.First().DisplayName}”和“{extra.DisplayName}”只能装一个，已保留前者。");
            }
        }
        PlanBlocker? missingLanguage = null;
        if (LanguageModeIds.IsTianmiaoPackage(LanguageModeIds.Parse(languageMode)) &&
            !pack.LanguageGroup.Options.Any(o => string.Equals(o.Id, languageMode, StringComparison.OrdinalIgnoreCase) &&
                                                 o.Components.Count > 0))
        {
            // 常见原因：管理器记住的是旧版（1.0）整合包文件夹。给出能照做的白话提示，替换通用的“缺源包”。
            missingLanguage = new PlanBlocker
            {
                Code = "LANGUAGE_NOT_IN_PACK",
                Message = $"当前导入的整合包（{pack.Version}）不带{LanguageModeIds.DisplayName(LanguageModeIds.Parse(languageMode))}。" +
                          "天邈1.05 从整合包 1.1 开始提供：请在「整合包」页点「选择分享文件夹…」，选 1.1 解压出来的文件夹；" +
                          "或者关掉管理器，改用 1.1 文件夹里的「启动模组管理器.cmd」打开。",
                Details = "整合包文件夹：" + result.PackRoot
            };
        }
        ExpandPackDependencies(pack, selected, result.Errors);
        result.SelectedComponents = selected.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
        result.LanguageMode = languageMode;
        if (result.Errors.Count > 0) return result;
        if (selected.Count == 0)
        {
            var emptyPlan = new PlanBuilder().Build(profile, inventory, [], new SelectionRequest
            {
                UseDefaultComponentsWhenEmpty = false,
                LanguageMode = LanguageModeIds.Parse(languageMode)
            });
            emptyPlan.Title = $"分享预设：{pack.PackId} {pack.Version}";
            emptyPlan.Blockers.Add(new PlanBlocker
            {
                Code = "NO_COMPONENTS_SELECTED",
                Message = "用户取消了全部可选组件；未生成任何文件操作。"
            });
            if (missingLanguage is not null)
            {
                emptyPlan.Blockers.RemoveAll(b => b.Code == "LANGUAGE_SOURCE_REQUIRED");
                emptyPlan.Blockers.Insert(0, missingLanguage);
            }
            result.Plan = emptyPlan;
            PlanFingerprint.Apply(emptyPlan, profile);
            return result;
        }

        var searchRoots = new List<string> { result.PackRoot, Path.Combine(result.PackRoot, "payload") };
        if (!string.IsNullOrWhiteSpace(_downloadDirectory)) searchRoots.Add(_downloadDirectory);
        if (additionalSearchRoots is not null) searchRoots.AddRange(additionalSearchRoots);
        var sourcePaths = ResolveSources(pack, result, searchRoots, explicitSources);
        var neededSourceIds = pack.Components.Where(c => selected.Contains(c.ComponentId))
            .Select(c => c.SourceId).Where(x => x is not null).Cast<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        for (var i = result.MissingSources.Count - 1; i >= 0; i--)
        {
            if (!neededSourceIds.Contains(result.MissingSources[i].SourceId, StringComparer.OrdinalIgnoreCase))
                result.MissingSources.RemoveAt(i);
        }
        if (result.MissingSources.Count > 0)
        {
            result.Errors.Add("还缺一些模组文件，暂时不能安装。请按下面的列表补齐。");
            return result;
        }

        var inspector = new SourceInspector(_dataRoot);
        var packages = new List<SourcePackage>();
        var sourceById = new Dictionary<string, SourcePackage>(StringComparer.OrdinalIgnoreCase);
        foreach (var source in pack.Sources)
        {
            if (!neededSourceIds.Contains(source.SourceId, StringComparer.OrdinalIgnoreCase)) continue;
            if (!sourcePaths.TryGetValue(source.SourceId, out var path)) continue;
            try
            {
                var inspected = inspector.InspectAsync(path, _archiveToolPath).GetAwaiter().GetResult();
                if (!string.Equals(inspected.SourceSha256, source.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    result.Errors.Add($"源 {source.SourceId} 的 SHA-256 在检查时变化，拒绝继续。");
                    continue;
                }
                inspected.LicenseNote = source.LicenseNote;
                inspected.SourceUrl = source.SourceUrl;
                inspected.IsRedistributable = source.RedistributionConfirmed;
                // The pack author pinned this exact file by SHA-256 and split it into named
                // components, so the generic "unverified Dain layout" caution does not apply.
                inspected.Warnings.RemoveAll(w => w.StartsWith("未匹配已验证的 Dain", StringComparison.Ordinal));
                sourceById[source.SourceId] = inspected;
                packages.Add(inspected);
            }
            catch (Exception ex)
            {
                result.Errors.Add($"无法检查 {source.FileName}：{ex.Message}");
            }
        }
        if (result.Errors.Count > 0 || packages.Count == 0)
        {
            if (packages.Count == 0) result.Errors.Add("没有可用的原包。");
            return result;
        }

        var selection = new SelectionRequest
        {
            LanguageMode = LanguageModeIds.Parse(languageMode),
            SelectedComponents = new HashSet<string>(StringComparer.OrdinalIgnoreCase),
            UseDefaultComponentsWhenEmpty = selectedComponents is null,
            AllowProtectedOverride = allowProtectedOverride,
            // 整合包作者已按 SHA-256 固定了 DAFix 文件（导入时已核对），并且玩家在组件里选中了它：
            // 作者的选择就是确认，不再另外弹确认框。若游戏目录里已有来源不同的 dinput8.dll，
            // 仍会单独阻止，需要玩家明确同意替换。
            DafixConsent = dafixConsent || pack.Components.Any(c =>
                string.Equals(c.RecipeId, "dafix-v1", StringComparison.OrdinalIgnoreCase) &&
                selected.Contains(c.ComponentId) &&
                pack.Sources.Any(src => string.Equals(src.SourceId, c.SourceId, StringComparison.OrdinalIgnoreCase) &&
                                        !string.IsNullOrWhiteSpace(src.Sha256))),
            AllowDafixLoaderReplacement = allowDafixLoaderReplacement,
            HybridFontOutputPath = hybridOutputPath,
            HybridFontOutputSha256 = hybridOutputSha256
        };
        // Publisher choices are defaults only. A receiver decision for the same resource
        // always wins and is applied last.
        var receiverKeys = new HashSet<string>(conflictOverrides?.Keys ?? [],
            StringComparer.OrdinalIgnoreCase);
        foreach (var authorChoice in pack.ConflictResolutions)
        {
            var key = authorChoice.ConflictId ?? authorChoice.ResourceKey;
            if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(authorChoice.ChosenSha256))
                continue;
            var receiverCovers = receiverKeys.Contains(key) ||
                                 (!string.IsNullOrWhiteSpace(authorChoice.ResourceKey) &&
                                  receiverKeys.Contains(authorChoice.ResourceKey!)) ||
                                 (!string.IsNullOrWhiteSpace(authorChoice.ConflictId) &&
                                  receiverKeys.Contains(authorChoice.ConflictId!));
            if (!receiverCovers)
                selection.ConflictResolutions[key] = authorChoice.ChosenSha256;
        }
        if (conflictOverrides is not null)
            foreach (var kv in conflictOverrides) selection.ConflictResolutions[kv.Key] = kv.Value;
        foreach (var c in pack.Components.Where(c => selected.Contains(c.ComponentId)))
        {
            if (string.IsNullOrWhiteSpace(c.SourceId)) continue;
            if (!sourceById.TryGetValue(c.SourceId, out var source)) continue;
            if (c.RecipeId == "dao-hybrid-font") continue;
            var mapped = MapRecipeToSourceComponents(c, source);
            if (mapped.Count == 0)
            {
                result.Errors.Add($"无法将组件 {c.ComponentId} 的配方 {c.RecipeId} 映射到原包结构。");
                continue;
            }
            foreach (var id in mapped) selection.SelectedComponents.Add(id);
        }
        var plan = new PlanBuilder().Build(profile, inventory, packages, selection);
        plan.Title = $"分享预设：{pack.PackId} {pack.Version}";
        plan.Notes.Add("分享计划按本机 GAME/USER 路径重新生成；未采用发布者绝对路径。");
        ValidatePresetConflictChoices(pack, plan, receiverKeys, result);
        var targetLanguage = selection.LanguageMode;
        if (targetLanguage is LanguageMode.English or LanguageMode.ThreeDmBilingual or LanguageMode.ThreeDmHybrid
            or LanguageMode.TianmiaoBilingual or LanguageMode.TianmiaoFont)
        {
            var langResult = new LanguageSwitchResult();
            var cleanupBlockers = new LanguageService(_dataRoot).AddLanguageCleanup(
                profile, inventory, plan, targetLanguage, langResult, allowProtectedOverride);
            plan.Blockers.AddRange(cleanupBlockers);
            result.LanguageCleanupTransactionIds = langResult.OldTransactionIds
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            plan.Kind = "share-language";
            PlanFingerprint.Apply(plan, profile);
        }
        if (missingLanguage is not null)
        {
            plan.Blockers.RemoveAll(b => b.Code == "LANGUAGE_SOURCE_REQUIRED");
            plan.Blockers.Add(missingLanguage);
        }
        if (targetLanguage == LanguageMode.Tianmiao)
            plan.Blockers.Add(new PlanBlocker
            {
                Code = "TIANMIAO_MANUAL",
                Message = "分享预设选择了天邈，但首版只提供检测与手动指引，不执行旧 EXE。"
            });
        foreach (var missing in result.MissingSources)
            plan.Blockers.Add(new PlanBlocker
            {
                Code = "SOURCE_MISSING",
                Message = $"缺少原包 {missing.FileName}（{missing.SourceId}）。",
                RelativePath = missing.FileName,
                Details = missing.Instructions
            });
        PlanFingerprint.Apply(plan, profile);
        result.ResolvedSources = sourcePaths;
        result.SourcePackages = packages;
        result.Plan = plan;
        return result;
    }

    private static void ValidatePresetConflictChoices(PackDocument pack, DeploymentPlan plan,
        HashSet<string> receiverKeys, PackImportResult result)
    {
        foreach (var authorChoice in pack.ConflictResolutions)
        {
            var key = authorChoice.ConflictId ?? authorChoice.ResourceKey;
            if (string.IsNullOrWhiteSpace(key)) continue;
            var receiverCovers = receiverKeys.Contains(key) ||
                                 (!string.IsNullOrWhiteSpace(authorChoice.ResourceKey) &&
                                  receiverKeys.Contains(authorChoice.ResourceKey!)) ||
                                 (!string.IsNullOrWhiteSpace(authorChoice.ConflictId) &&
                                  receiverKeys.Contains(authorChoice.ConflictId!));
            if (receiverCovers) continue;
            var conflict = plan.Conflicts.FirstOrDefault(c =>
                (!string.IsNullOrWhiteSpace(authorChoice.ResourceKey) &&
                 c.ResourceKey.Equals(authorChoice.ResourceKey, StringComparison.OrdinalIgnoreCase)) ||
                c.ConflictId.Equals(key, StringComparison.OrdinalIgnoreCase));
            if (conflict is null)
            {
                // Presets are written for every combination of optional components; one that
                // does not occur with the player's selection is simply unused, not a problem.
                continue;
            }
            var currentCandidates = conflict.Candidates.Select(c => c.Sha256)
                .Where(Hashing.IsHexSha256)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var presetCandidates = authorChoice.Candidates.Where(Hashing.IsHexSha256)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var stale = string.IsNullOrWhiteSpace(authorChoice.ChosenSha256) ||
                        !currentCandidates.Contains(authorChoice.ChosenSha256) ||
                        (presetCandidates.Count > 0 && !presetCandidates.SetEquals(currentCandidates)) ||
                        (!string.IsNullOrWhiteSpace(authorChoice.Scope) &&
                         !string.IsNullOrWhiteSpace(conflict.Scope) &&
                         !authorChoice.Scope.Equals(conflict.Scope, StringComparison.OrdinalIgnoreCase));
            if (!stale) continue;
            conflict.ChosenSha256 = null;
            conflict.Decision = null;
            conflict.Blocking = true;
            plan.Blockers.Add(new PlanBlocker
            {
                Code = "PACK_CONFLICT_STALE",
                Message = $"预设冲突决定“{conflict.ResourceKey}”与接收端候选集合/作用域不一致；" +
                          "已忽略作者选择，需接收者重新核对。",
                RelativePath = conflict.RelativePath,
                ConflictId = conflict.ConflictId,
                CanOverride = true,
                Details = "预设候选：" + string.Join("、", presetCandidates.Select(x => x[..12])) +
                          "；本机候选：" + string.Join("、", currentCandidates.Select(x => x[..12]))
            });
            result.Warnings.Add($"预设冲突“{conflict.ResourceKey}”候选/作用域已变化，需重新选择。");
        }
        foreach (var receiver in receiverKeys)
        {
            var conflict = plan.Conflicts.FirstOrDefault(c =>
                c.ResourceKey.Equals(receiver, StringComparison.OrdinalIgnoreCase) ||
                c.ConflictId.Equals(receiver, StringComparison.OrdinalIgnoreCase));
            if (conflict is null) continue;
            if (!string.IsNullOrWhiteSpace(conflict.ChosenSha256)) continue;
            // A receiver choice value may be a SHA; PlanBuilder only leaves it unset when it
            // did not match the current candidates.
            result.Warnings.Add($"接收者冲突选择“{receiver}”已失效（候选变化），请重新选择。");
        }
    }

    private Dictionary<string, string> ResolveSources(PackDocument pack, PackImportResult result,
        IEnumerable<string> searchRoots, IReadOnlyDictionary<string, string>? explicitSources)
    {
        var found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var source in pack.Sources)
        {
            var tried = new List<string>();
            string? match = null;
            string? mismatchReason = null;
            if (explicitSources is not null &&
                explicitSources.TryGetValue(source.SourceId, out var explicitPath))
            {
                if (VerifySource(explicitPath, source, out var reason)) match = explicitPath;
                else mismatchReason = reason;
                tried.Add(explicitPath);
            }
            if (source.Availability == "embedded" && match is null)
            {
                try
                {
                    var payload = SafePath.CombineUnderRoot(result.PackRoot, source.PayloadPath!);
                    tried.Add(payload);
                    if (VerifySource(payload, source, out var reason)) match = payload;
                    else mismatchReason = reason;
                }
                catch (Exception ex)
                {
                    result.Errors.Add($"payloadPath 非法：{ex.Message}");
                    mismatchReason = ex.Message;
                }
            }
            if (match is null)
            {
                foreach (var root in searchRoots.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    foreach (var candidate in EnumerateCandidates(root, source.FileName))
                    {
                        if (tried.Contains(candidate, StringComparer.OrdinalIgnoreCase)) continue;
                        tried.Add(candidate);
                        if (VerifySource(candidate, source, out var reason))
                        {
                            match = candidate;
                            break;
                        }
                        mismatchReason = reason;
                    }
                    if (match is not null) break;
                }
            }
            if (match is not null)
            {
                found[source.SourceId] = match;
                if (source.Availability == "embedded" &&
                    !Path.GetFullPath(match).StartsWith(Path.GetFullPath(result.PackRoot) +
                        Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    result.Warnings.Add($"内置源 {source.SourceId} 实际来自包外替代文件；已按 SHA-256 校验。");
            }
            else
            {
                result.MissingSources.Add(new PackMissingSource
                {
                    SourceId = source.SourceId,
                    FileName = source.FileName,
                    ExpectedSha256 = source.Sha256,
                    Availability = source.Availability,
                    TriedPaths = tried.Select(p => RedactForPack(p, result.PackRoot)).ToList(),
                    Reason = mismatchReason ?? "未找到",
                    SourceUrl = source.SourceUrl,
                    Instructions = source.SourceUrl is null
                        ? "从原发布页取得同名且 SHA-256 完全匹配的原包，放入分享包目录或下载目录后重试。"
                        : $"从来源页取得原包（不自动下载）：{source.SourceUrl}；放入下载目录后重试，文件名可不同但 SHA-256 必须匹配。"
                });
            }
        }
        return found;
    }

    private static IEnumerable<string> EnumerateCandidates(string root, string fileName)
    {
        var direct = Path.Combine(root, fileName);
        if (File.Exists(direct)) yield return direct;
        var payload = Path.Combine(root, "payload", fileName);
        if (File.Exists(payload)) yield return payload;
        var userInput = Path.Combine(root, "user-input", fileName);
        if (File.Exists(userInput)) yield return userInput;
        var count = 0;
        IEnumerable<string> recursive;
        try
        {
            recursive = Directory.EnumerateFiles(root, fileName, new EnumerationOptions
            {
                RecurseSubdirectories = true,
                IgnoreInaccessible = true,
                AttributesToSkip = FileAttributes.ReparsePoint
            });
        }
        catch { yield break; }
        foreach (var p in recursive)
        {
            if (++count > 10_000) break;
            yield return p;
        }
    }

    private static bool VerifySource(string path, PackSource source, out string reason)
    {
        reason = "";
        if (!File.Exists(path))
        {
            reason = "文件不存在";
            return false;
        }
        if (SafePath.LooksAbsolute(source.FileName))
        {
            reason = "清单文件名不得是绝对路径";
            return false;
        }
        var hash = Hashing.Sha256File(path);
        if (!string.Equals(hash, source.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            reason = $"同名但 SHA-256 不符（实际 {hash[..12]}…，预期 {source.Sha256[..12]}…）";
            return false;
        }
        return true;
    }

    public static List<string> MapRecipeToSourceComponents(PackComponent component, SourcePackage source)
    {
        var recipe = component.RecipeId.ToLowerInvariant();
        List<ComponentDefinition> matches;
        if (recipe == "tactics-base")
            matches = source.Components.Where(c => c.ComponentId == "tactics-sp").ToList();
        else if (recipe == "tactics-awakening")
            matches = source.Components.Where(c => c.ComponentId == "tactics-ep1").ToList();
        else if (recipe is "3dm-v1.2" or "3dm-bilingual")
            matches = source.Components.Where(c => c.IsLanguage).ToList();
        else if (recipe.StartsWith("tianmiao", StringComparison.Ordinal))
            matches = source.Components.Where(c => c.IsLanguage &&
                string.Equals(c.ComponentId, component.ComponentId, StringComparison.OrdinalIgnoreCase)).ToList() is { Count: > 0 } exact
                ? exact
                : source.Components.Where(c => c.IsLanguage).ToList();
        else if (recipe == "dafix-v1")
            matches = source.Components.Where(c => c.Scope == ComponentScope.Dafix).ToList();
        else
            matches = source.Components.Where(c =>
                string.Equals(c.ComponentId, component.ComponentId, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(c.RecipeId, component.RecipeId, StringComparison.OrdinalIgnoreCase)).ToList();
        if (matches.Count == 0 && source.Components.Count == 1 && !source.Components[0].IsLanguage)
            matches = source.Components.ToList();
        return matches.Select(c => c.ComponentId).ToList();
    }

    private static void ExpandPackDependencies(PackDocument pack, HashSet<string> selected, List<string> errors)
    {
        var byId = pack.Components.ToDictionary(c => c.ComponentId, StringComparer.OrdinalIgnoreCase);
        var queue = new Queue<string>(selected);
        while (queue.Count > 0)
        {
            var id = queue.Dequeue();
            if (!byId.TryGetValue(id, out var component)) continue;
            foreach (var req in component.Requires)
            {
                if (!byId.ContainsKey(req))
                {
                    errors.Add($"组件 {id} 依赖缺失：{req}");
                    continue;
                }
                if (selected.Add(req)) queue.Enqueue(req);
            }
        }
    }

    private static void DetectDependencyCycles(List<PackComponent> components)
    {
        var byId = components.ToDictionary(c => c.ComponentId, StringComparer.OrdinalIgnoreCase);
        var state = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        void Visit(string id)
        {
            if (!byId.TryGetValue(id, out var component)) return;
            if (state.GetValueOrDefault(id) == 1)
                throw new InvalidDataException($"组件依赖形成环：{id}");
            if (state.GetValueOrDefault(id) == 2) return;
            state[id] = 1;
            foreach (var req in component.Requires) Visit(req);
            state[id] = 2;
        }
        foreach (var c in byId.Keys) Visit(c);
    }

    private static PackLanguageGroup DefaultLanguageGroup() => new()
    {
        Default = "keep-existing",
        Exclusive = true,
        Options =
        [
            new PackLanguageOption { Id = "keep-existing", Components = [] },
            new PackLanguageOption { Id = "english", Components = [] },
            new PackLanguageOption { Id = "tianmiao", Components = [], Mode = "manual-guide" },
            new PackLanguageOption { Id = "3dm-bilingual", Components = [] },
            new PackLanguageOption { Id = "3dm-hybrid", Components = [] }
        ]
    };

    private static string RedactForPack(string path, string packRoot)
    {
        try { return Path.GetRelativePath(packRoot, path); }
        catch { return Path.GetFileName(path); }
    }

    public PackExportResult Export(PackExportRequest request)
    {
        var result = new PackExportResult();
        try
        {
            if (request.Distribution is not ("manifest-only" or "offline"))
                return ExportFail("SHARE_SCHEMA", "distribution 必须是 manifest-only 或 offline。", result);
            if (string.IsNullOrWhiteSpace(request.PackId))
                return ExportFail("SHARE_SCHEMA", "packId 不能为空。", result);
            var output = Path.GetFullPath(request.OutputDirectory);
            if (Directory.Exists(output) && Directory.EnumerateFileSystemEntries(output).Any())
                return ExportFail("SHARE_OUTPUT_NOT_EMPTY", "输出目录必须为空，避免覆盖已有分享包。", result);
            Directory.CreateDirectory(output);
            result.OutputDirectory = output;
            var pack = new PackDocument
            {
                SchemaVersion = 2,
                PackId = request.PackId,
                Version = request.Version,
                Distribution = request.Distribution,
                Game = new PackGame { AppId = 47810 },
                LanguageGroup = DefaultLanguageGroup(),
                ConflictResolutions = request.ConflictResolutions
                    .Where(r => !string.IsNullOrWhiteSpace(r.ChosenSha256))
                    .ToList(),
                AdvancedOptions = new PackAdvancedOptions
                {
                    Items =
                    [
                        new PackAdvancedOption
                        {
                            Id = "laa-4gb",
                            Mode = "guidance-only",
                            DisplayName = "4GB / LAA 高级选项",
                            SourceUrl = "https://ntcore.com/4gb-patch/",
                            VerificationNote = "No verified Steam launch evidence is bundled in this pack; " +
                                               "the manager's auto-write button stays disabled without LAA-F.",
                            GuidanceFile = "LAA_4GB_GUIDE.txt",
                            RequiresLocalExe = true,
                            CanBeTriggeredByPack = false
                        }
                    ]
                }
            };
            var payloadDir = Path.Combine(output, "payload");
            var licenses = new List<string>();
            var embeddedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in request.Entries)
            {
                var source = entry.Source;
                if (!Hashing.IsHexSha256(source.SourceSha256))
                    return ExportFail("SHARE_SOURCE_INVALID", $"源 {source.DisplayName} 缺少有效 SHA-256。", result);
                var isGameResource = request.Profile is not null &&
                    (SafePath.IsWithin(request.Profile.GameRoot, source.SourcePath) ||
                     SafePath.IsWithin(request.Profile.UserRoot, source.SourcePath));
                if (isGameResource)
                    return ExportFail("SHARE_GAME_RESOURCE",
                        "不得把已安装的游戏/用户目录内容导出为分享原包。", result);
                var fileName = Path.GetFileName(source.SourcePath);
                if (string.IsNullOrWhiteSpace(fileName) || SafePath.LooksAbsolute(fileName))
                    return ExportFail("SHARE_SOURCE_INVALID", "源文件名无效。", result);
                var packSource = new PackSource
                {
                    SourceId = source.SourceId,
                    Version = entry.Version ?? "1.0",
                    FileName = fileName,
                    Sha256 = source.SourceSha256,
                    SourceUrl = entry.SourceUrl,
                    LicenseNote = entry.LicenseNote,
                    RedistributionConfirmed = entry.AllowRedistribution,
                    Availability = "user-supplied"
                };
                if (request.Distribution == "offline" && entry.AllowRedistribution &&
                    !string.IsNullOrWhiteSpace(entry.LicenseNote))
                {
                    if (source.IsFolder)
                    {
                        result.Warnings.Add($"目录源 {source.DisplayName} 不自动打包；仅以清单引用。");
                    }
                    else if (!embeddedNames.Add(fileName))
                    {
                        result.Warnings.Add($"多个源使用同一文件名 {fileName}；仅保留第一个内置，其余改为引用。");
                    }
                    else
                    {
                        Directory.CreateDirectory(payloadDir);
                        var payloadName = SafePath.ValidateRelative(fileName);
                        var payloadPath = Path.Combine(payloadDir, payloadName);
                        FileSystemUtil.CopyFileDurable(source.SourcePath, payloadPath, overwrite: false);
                        if (Hashing.Sha256File(payloadPath) != source.SourceSha256)
                            return ExportFail("SHARE_SOURCE_CHANGED", $"源 {fileName} 在导出时变化。", result);
                        packSource.Availability = "embedded";
                        packSource.PayloadPath = "payload/" + payloadName;
                        result.EmbeddedSources.Add(fileName);
                        licenses.Add($"{fileName}\n  SHA-256: {source.SourceSha256}\n  许可/出处: {entry.LicenseNote}\n  来源: {entry.SourceUrl ?? "未提供"}\n");
                    }
                }
                else if (request.Distribution == "offline" && !entry.AllowRedistribution)
                {
                    result.Warnings.Add($"{fileName} 未确认再分发许可，离线包只引用、不内置。");
                }
                if (packSource.Availability != "embedded")
                    result.ReferencedOnlySources.Add(fileName);
                pack.Sources.Add(packSource);

                foreach (var component in source.Components.Where(c => entry.ComponentIds.Contains(c.ComponentId,
                             StringComparer.OrdinalIgnoreCase)))
                {
                    pack.Components.Add(new PackComponent
                    {
                        ComponentId = component.ComponentId,
                        SourceId = source.SourceId,
                        DisplayName = component.DisplayName,
                        RecipeId = component.RecipeId,
                        Requires = component.Requires.ToList(),
                        Optional = component.Optional,
                        DefaultSelected = component.DefaultSelected
                    });
                }
            }
            if (pack.Components.Count == 0)
                return ExportFail("SHARE_EMPTY", "没有可导出的组件。", result);
            pack.Components = pack.Components.GroupBy(c => c.ComponentId, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First()).ToList();
            if (request.LanguageMode is "3dm-bilingual" or "3dm-hybrid")
            {
                var languageComponents = pack.Components.Where(c => c.RecipeId.StartsWith("3dm",
                        StringComparison.OrdinalIgnoreCase))
                    .Select(c => c.ComponentId).ToList();
                if (request.LanguageMode == "3dm-hybrid")
                {
                    var lang = pack.Components.FirstOrDefault(c =>
                        c.RecipeId.StartsWith("3dm", StringComparison.OrdinalIgnoreCase));
                    if (lang is not null && pack.Components.All(c => c.ComponentId != "hybrid-font"))
                    {
                        pack.Components.Add(new PackComponent
                        {
                            ComponentId = "hybrid-font",
                            SourceId = lang.SourceId,
                            DisplayName = "本地生成混合字体",
                            RecipeId = "dao-hybrid-font",
                            Requires = [lang.ComponentId],
                            Optional = true,
                            DefaultSelected = false,
                            BuildInput = new PackBuildInput
                            {
                                Erf = "game-core-gui",
                                Gfx = "3dm-original-font",
                                Ttf = "player-font-medium",
                                BuilderId = "dao-hybrid-font-builder"
                            }
                        });
                    }
                }
                if (languageComponents.Count > 0)
                {
                    pack.LanguageGroup.Options.First(o => o.Id == "3dm-bilingual").Components =
                        languageComponents.ToList();
                    pack.LanguageGroup.Options.First(o => o.Id == "3dm-hybrid").Components =
                        languageComponents.Concat(pack.Components.Where(c => c.ComponentId == "hybrid-font")
                            .Select(c => c.ComponentId)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                }
            }
            var allIds = pack.Components.Select(c => c.ComponentId).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var c in pack.Components.Where(c => c.Requires.Any(r => !allIds.Contains(r))))
                result.Warnings.Add($"组件 {c.ComponentId} 的依赖不在导出集合中。");
            var json = JsonSerializer.Serialize(pack, JsonDefaults.CamelCase);
            ValidateNoPortableLeak(json);
            File.WriteAllText(Path.Combine(output, "pack.json"), json, new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(output, "START_HERE.txt"), BuildStartHere(request, pack),
                new UTF8Encoding(false));
            File.WriteAllText(Path.Combine(output, "LAA_4GB_GUIDE.txt"), BuildLaaGuide(),
                new UTF8Encoding(false));
            Directory.CreateDirectory(Path.Combine(output, "LICENSES"));
            File.WriteAllText(Path.Combine(output, "LICENSES", "SOURCES.txt"),
                licenses.Count == 0
                    ? "本包未内置第三方原包；所有源由收件人按清单自行提供。\n"
                    : string.Join("\n", licenses), new UTF8Encoding(false));
            result.Success = true;
            result.PackJsonPath = Path.Combine(output, "pack.json");
            return result;
        }
        catch (Exception ex)
        {
            return ExportFail("SHARE_EXPORT_FAILED", ex.Message, result);
        }
    }

    private static void ValidateNoPortableLeak(string json)
    {
        if (AbsoluteWindowsPath().IsMatch(json))
            throw new InvalidDataException("导出配置包含绝对 Windows 路径，已拒绝。");
        if (json.Contains("\\Users\\", StringComparison.OrdinalIgnoreCase) &&
            json.Contains("@", StringComparison.Ordinal))
            throw new InvalidDataException("导出配置疑似包含用户目录或账号信息，已拒绝。");
    }

    private static string BuildLaaGuide()
    {
        return """
4GB / LAA 高级选项：仅指引，不随分享包提供 EXE 或工具

本分享包不会触发、替换或上传 DAOrigins.exe。游戏主程序和玩家自带的替换版必须由每台机器本机提供。
常规安装与分享清单永远不能触发 LAA 事务。

官方工具页：https://ntcore.com/4gb-patch/
Steam 受保护构建对照：https://github.com/arastella625/DAORework

在安装完成页或首页详细信息中打开“4GB / LAA 高级选项”。内置按钮可生成只修改 LAA 位的副本，无需另选工具。
管理器只有在以下条件全部满足时才允许进入独立的可撤销替换预览：
1. 当前 DAOrigins.exe 的构建/版本/SHA-256 有同版真实 Steam 启动证据（LAA-F）；
2. 使用内置修补，或明确选择并确认第三方 4GB 工具的固定 SHA-256；
3. 只修改私有暂存副本，且字节差异仅限 COFF Characteristics 的 LAA 位；
4. 玩家再次确认替换；事务会先备份并能撤销。

没有 LAA-F 证据时，内置按钮只生成待实测副本，保留现有游戏 EXE。
“已开启 LAA”不等于“这个版本经 Steam 实机验证可启动”。
""";
    }

    private static string BuildStartHere(PackExportRequest request, PackDocument pack)
    {
        var text = new StringBuilder();
        text.AppendLine("《龙腾世纪：起源》整合包");
        text.AppendLine($"packId: {pack.PackId}  版本: {pack.Version}  形式: {pack.Distribution}");
        text.AppendLine();
        text.AppendLine("使用方法：");
        text.AppendLine("1. 双击同目录的便携管理器（或其 DaoModManager.exe）。");
        text.AppendLine("2. 管理器自动识别本机 Steam 终极版与 BioWare 用户目录；多个候选时请手动确认。");
        text.AppendLine("3. 打开本目录的 pack.json 导入预设，选择玩法组件与语言。");
        text.AppendLine("4. 检查新增/覆盖/移除与冲突，确认一次完成安装。");
        text.AppendLine();
        if (request.Distribution == "manifest-only")
            text.AppendLine("这是清单版：原包需按 pack.json 中的来源与 SHA-256 自行提供，管理器不会联网下载。");
        else
            text.AppendLine("这是离线版：仅内置明确允许再分发的原包；其余仍需收件人提供。");
        text.AppendLine();
        text.AppendLine("本包不包含游戏主程序、官方 DLC、存档、私人汉化或 Steam 账号。");
        return text.ToString();
    }

    private static PackExportResult ExportFail(string code, string message, PackExportResult result)
    {
        result.Success = false;
        result.ErrorCode = code;
        result.Message = message;
        return result;
    }

    [GeneratedRegex(@"""(?:[A-Za-z]:\\|\\\\|/)")]
    private static partial Regex AbsoluteWindowsPath();
}
