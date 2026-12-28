using System.Diagnostics;
using DaoModManager.Core.AddIns;
using DaoModManager.Core.Advanced;
using DaoModManager.Core.Archives;
using DaoModManager.Core.Auxiliary;
using DaoModManager.Core.Detection;
using DaoModManager.Core.Display;
using DaoModManager.Core.Language;
using DaoModManager.Core.Models;
using DaoModManager.Core.Planning;
using DaoModManager.Core.Scan;
using DaoModManager.Core.Sharing;
using DaoModManager.Core.Sources;
using DaoModManager.Core.Transactions;
using DaoModManager.Core.Util;

namespace DaoModManager.App;

public sealed class AppHost
{
    private readonly string? _dataRootOverride;
    public AppHost(string? dataRootOverride = null) => _dataRootOverride = dataRootOverride;
    public AppSettings Settings { get; private set; } = new();
    public PathDiscoveryResult? Discovery { get; private set; }
    public AppProfile? Profile { get; private set; }
    public InventorySnapshot? Inventory { get; private set; }
    public List<SourcePackage> Packages { get; } = new();
    public HashSet<string> SelectedComponents { get; } = new(StringComparer.OrdinalIgnoreCase);
    public bool SelectionExplicit { get; set; }
    private LanguageMode _languageMode = LanguageMode.KeepExisting;
    private bool _loadingState;
    public LanguageMode LanguageMode
    {
        get => _languageMode;
        set
        {
            if (_languageMode == value) return;
            _languageMode = value;
            if (!_loadingState) SaveProfileState();
        }
    }
    public Dictionary<string, string> Resolutions { get; } = new(StringComparer.OrdinalIgnoreCase);
    public List<PackConflictResolution> AppliedConflictResolutions { get; } = new();
    public bool DafixConsent { get; set; }
    public bool AllowDafixLoader { get; set; }
    public bool ProtectedOverride { get; set; }
    public string? HybridOutputPath { get; set; }
    public string? HybridOutputSha { get; set; }
    public DeploymentPlan? Plan { get; set; }
    public PackImportResult? PackImport { get; private set; }
    public string? PackRoot { get; private set; }
    public HashSet<string>? PackSelectedComponents { get; set; }
    public Dictionary<string, string> PackSourceOverrides { get; } = new(StringComparer.OrdinalIgnoreCase);
    public string? LastError { get; private set; }
    public LanguageSwitchResult? LastLanguageResult { get; private set; }
    private int _previewRevision;
    public void InvalidatePreview()
    {
        Interlocked.Increment(ref _previewRevision);
        Plan = null;
        PackImport = null;
        LastLanguageResult = null;
    }
    public bool IsApplying { get; private set; }

    public event EventHandler? Changed;

    private DisplayNameService? _displayNames;
    public DisplayNameService DisplayNames => _displayNames ??= new DisplayNameService(DataRoot);

    public string DataRoot => Settings.DataRoot;
    public string ArchiveTool
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(Settings.ArchiveToolPath) && File.Exists(Settings.ArchiveToolPath))
                return Settings.ArchiveToolPath!;
            var bundled = AppPaths.FindBundled7Zip();
            return bundled;
        }
    }

    public string SevenZipVersion
    {
        get
        {
            if (string.IsNullOrWhiteSpace(ArchiveTool)) return "未找到";
            try
            {
                var v = FileVersionInfo.GetVersionInfo(ArchiveTool).FileVersion;
                return string.IsNullOrWhiteSpace(v) ? "已检测" : v;
            }
            catch { return "已检测"; }
        }
    }

    public void Initialize()
    {
        var defaultData = _dataRootOverride ?? AppPaths.DefaultDataRoot;
        try
        {
            if (File.Exists(AppPaths.SettingsFile(defaultData)))
            {
                Settings = FileSystemUtil.ReadJson<AppSettings>(AppPaths.SettingsFile(defaultData)) ?? new AppSettings();
            }
        }
        catch (Exception ex)
        {
            LastError = "读取设置失败，已使用默认值：" + ex.Message;
        }
        if (_dataRootOverride is not null || string.IsNullOrWhiteSpace(Settings.DataRoot)) Settings.DataRoot = defaultData;
        AppPaths.EnsureDataDirectories(Settings.DataRoot);
        if (string.IsNullOrWhiteSpace(Settings.ArchiveToolPath) || !File.Exists(Settings.ArchiveToolPath))
            Settings.ArchiveToolPath = AppPaths.FindBundled7Zip();
        if (!File.Exists(Settings.SteamExePath))
        {
            var steam = AppPaths.FindSteamExe(Discovery?.SteamPath);
            Settings.SteamExePath = string.IsNullOrEmpty(steam) ? null : steam;
        }
        // Python is optional. Do not select an unrelated interpreter on another PC.
        if (!File.Exists(Settings.PythonPath)) Settings.PythonPath = null;
        SaveSettings();
    }

    public void SaveSettings()
    {
        try
        {
            Directory.CreateDirectory(Settings.DataRoot);
            FileSystemUtil.AtomicJson(AppPaths.SettingsFile(Settings.DataRoot), Settings);
        }
        catch (Exception ex) { LastError = "无法保存设置，请检查数据目录权限。" + ex.Message; }
    }

    public async Task DiscoverAsync()
    {
        if(IsApplying) throw new InvalidOperationException("写入过程中不能切换目录。");
        var found = await Task.Run(() => new PathDiscovery().Discover()).ConfigureAwait(false);
        if(IsApplying) return;
        Discovery = found;
        if (!File.Exists(Settings.SteamExePath))
        {
            var exe = AppPaths.FindSteamExe(Discovery.SteamPath);
            if (!string.IsNullOrEmpty(exe)) Settings.SteamExePath = exe;
        }
        var savedGame = Settings.GameRoot;
        var savedUser = Settings.UserRoot;
        var discovery = new PathDiscovery();
        var gameValid = !string.IsNullOrWhiteSpace(savedGame) && discovery.ValidateGameRoot(savedGame!).Valid;
        var userValid = !string.IsNullOrWhiteSpace(savedUser) && discovery.ValidateUserRoot(savedUser!).Valid;
        if (gameValid && userValid)
        {
            SetProfile(savedGame!, savedUser!, save: false);
        }
        else
        {
            var games = Discovery.GameCandidates.Where(c => c.IsValid).ToList();
            var users = Discovery.UserCandidates.Where(c => c.IsValid).ToList();
            if (games.Count == 1 && users.Count == 1)
                SetProfile(games[0].Path, users[0].Path, save: false);
            else
            {
                InvalidatePreview();
                Inventory = null;
                Profile = null;
                Packages.Clear();
                SelectedComponents.Clear();
                Resolutions.Clear();
                PackSelectedComponents = null;
                PackSourceOverrides.Clear();
                PackRoot = null;
                DafixConsent = AllowDafixLoader = ProtectedOverride = false;
            }
        }
    }

    public void SetProfile(string gameRoot, string userRoot, bool save = true)
    {
        if(IsApplying) throw new InvalidOperationException("写入过程中不能切换目录。");
        var discovery = new PathDiscovery();
        var game = discovery.ValidateGameRoot(gameRoot);
        var user = discovery.ValidateUserRoot(userRoot);
        if (!game.Valid) throw new InvalidOperationException("游戏目录证据不足：" + string.Join("；", game.Evidence));
        if (!user.Valid) throw new InvalidOperationException("用户目录证据不足：" + string.Join("；", user.Evidence));
        InvalidatePreview();
        Inventory = null;
        PackSelectedComponents = null;
        PackSourceOverrides.Clear();
        PackRoot = null;
        DafixConsent = AllowDafixLoader = ProtectedOverride = false;
        Profile = new AppProfile
        {
            ProfileId = "local",
            GameRoot = Path.GetFullPath(gameRoot),
            UserRoot = Path.GetFullPath(userRoot),
            SteamPath = Discovery?.SteamPath ?? "",
            ArchiveToolPath = string.IsNullOrWhiteSpace(ArchiveTool) ? null : ArchiveTool,
            DataRoot = Settings.DataRoot,
            DownloadDirectory = Settings.DownloadDirectory,
            HighlighterPath = Settings.HighlighterPath,
            HighlighterSha256 = Settings.HighlighterSha256,
            PythonPath = Settings.PythonPath,
            HybridBuilderPath = Settings.HybridBuilderPath,
            HybridBuilderSha256 = Settings.HybridBuilderSha256
        };
        if (save)
        {
            Settings.GameRoot = Profile.GameRoot;
            Settings.UserRoot = Profile.UserRoot;
            SaveSettings();
        }
        LoadProfileState();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void SaveProfileState()
    {
        if (Profile is null) return;
        try
        {
            var state = new ProfileLibraryState
            {
                Sources = Packages.ToList(),
                SelectedComponents = SelectedComponents.ToList(),
                ConflictResolutions = new Dictionary<string, string>(Resolutions, StringComparer.OrdinalIgnoreCase),
                LanguageMode = LanguageModeIds.ToId(LanguageMode),
                SelectionExplicit = SelectionExplicit,
                PackRoot = PackRoot,
                PackSelectedComponents = PackSelectedComponents?.ToList() ?? new List<string>(),
                HybridOutputPath = HybridOutputPath,
                HybridOutputSha256 = HybridOutputSha,
                AppliedConflictResolutions = AppliedConflictResolutions
                    .Select(CloneConflictResolution).ToList()
            };
            new ProfileLibraryStore(DataRoot).Save(Profile, state);
        }
        catch (Exception ex)
        {
            LastError = "保存来源库失败：" + ex.Message;
        }
    }

    private void LoadProfileState()
    {
        if (Profile is null) return;
        _loadingState = true;
        try
        {
            var state = new ProfileLibraryStore(DataRoot).Load(Profile);
            Packages.Clear();
            Packages.AddRange(state.Sources);
            SelectedComponents.Clear();
            foreach (var id in state.SelectedComponents) SelectedComponents.Add(id);
            Resolutions.Clear();
            foreach (var kv in state.ConflictResolutions) Resolutions[kv.Key] = kv.Value;
            _languageMode = LanguageModeIds.Parse(state.LanguageMode);
            SelectionExplicit = state.SelectionExplicit;
            PackRoot = Directory.Exists(state.PackRoot ?? "") ? state.PackRoot : null;
            // 重启后按“作者默认 + 已安装”重新算勾选（见 ImportPackAsync），不沿用上次没应用的勾选。
            PackSelectedComponents = null;
            HybridOutputPath = File.Exists(state.HybridOutputPath ?? "") ? state.HybridOutputPath : null;
            HybridOutputSha = HybridOutputPath is null ? null : state.HybridOutputSha256;
            AppliedConflictResolutions.Clear();
            AppliedConflictResolutions.AddRange(state.AppliedConflictResolutions
                .Select(CloneConflictResolution));
        }
        finally { _loadingState = false; }
    }

    private static PackConflictResolution CloneConflictResolution(PackConflictResolution r) => new()
    {
        ConflictId = r.ConflictId,
        ResourceKey = r.ResourceKey,
        Scope = r.Scope,
        ChosenSha256 = r.ChosenSha256,
        Candidates = r.Candidates.ToList()
    };

    public async Task<InventorySnapshot?> ScanAsync(IProgress<ProgressEvent>? progress = null,
        CancellationToken ct = default)
    {
        if (Profile is null) return null;
        var scanning = Profile;
        scanning.ArchiveToolPath = string.IsNullOrWhiteSpace(ArchiveTool) ? null : ArchiveTool;
        var snapshot = await Task.Run(() =>
        {
            var scanner = new InventoryScanner(DataRoot, progress);
            return scanner.Scan(scanning, ct);
        }, ct).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        if (!ReferenceEquals(scanning,Profile)) throw new OperationCanceledException("目录已更改，请重新扫描。");
        Inventory = snapshot;
        Changed?.Invoke(this, EventArgs.Empty);
        return snapshot;
    }

    public async Task<(List<SourcePackage> Added, List<string> Errors)> ImportPathsAsync(
        IEnumerable<string> paths, IProgress<ProgressEvent>? progress = null, CancellationToken ct = default)
    {
        var added = new List<SourcePackage>();
        var errors = new List<string>();
        var inspector = new SourceInspector(DataRoot);
        foreach (var raw in paths)
        {
            ct.ThrowIfCancellationRequested();
            var path = raw;
            if (File.Exists(path) && Path.GetFileName(path).Equals("pack.json",StringComparison.OrdinalIgnoreCase))
            {
                errors.Add(Ui.T("请从整合包页导入 pack.json。"));
                continue;
            }
            try
            {
                SourcePackage package;
                if (Directory.Exists(path) && File.Exists(Path.Combine(path, "pack.json")))
                {
                    // Directory is a sharing pack, not a mod folder.
                    errors.Add($"“{Path.GetFileName(path)}”是分享整合包，请使用“分享与语言”页导入。");
                    continue;
                }
                package = await inspector.InspectAsync(path, ArchiveTool, progress, ct);
                if (Packages.Concat(added).Any(p => p.SourceSha256.Equals(package.SourceSha256,
                        StringComparison.OrdinalIgnoreCase)))
                {
                    errors.Add($"{Path.GetFileName(path)} 已导入（相同 SHA-256）。");
                    continue;
                }
                added.Add(package);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                errors.Add($"{Path.GetFileName(path)}：{ex.Message}");
            }
        }
        ct.ThrowIfCancellationRequested();
        foreach(var package in added)
        {
            Packages.Add(package);
            foreach (var component in package.Components.Where(c => c.DefaultSelected && !c.IsLanguage))
                SelectedComponents.Add(component.ComponentId);
        }
        SaveProfileState();
        Changed?.Invoke(this, EventArgs.Empty);
        return (added, errors);
    }

    public void RemovePackage(string sourceId)
    {
        var package = Packages.FirstOrDefault(p => p.SourceId == sourceId);
        if (package is null) return;
        Packages.Remove(package);
        foreach (var component in package.Components)
            SelectedComponents.Remove(component.ComponentId);
        SaveProfileState();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public async Task<DeploymentPlan> RebuildPlanAsync()
    {
        if (string.Equals(Plan?.Kind, "language-switch", StringComparison.OrdinalIgnoreCase))
        {
            var lang = BuildLanguagePlan();
            if (lang.Plan is null)
                throw new InvalidOperationException(lang.Message + " " +
                    string.Join("；", lang.Blockers.Select(b => b.Message)));
            return lang.Plan;
        }
        if (PackRoot is not null && PackImport is not null)
        {
            var result = await ImportPackAsync(PackRoot, LanguageModeIds.ToId(LanguageMode));
            if (result?.Plan is null)
                throw new InvalidOperationException(string.Join("；", result?.Errors ?? ["无法重建分享计划。"]));
            return result.Plan;
        }
        return BuildPlan();
    }

    /// <summary>
    /// 本次手动选择优先；没选的冲突沿用之前已经应用过的决定（例如整合包预设的高清材质取舍），
    /// 这样从「模组」页重新生成预览时不会把已解决的冲突又摆出来。
    /// </summary>
    private Dictionary<string, string> MergedResolutions()
    {
        var merged = new Dictionary<string, string>(Resolutions, StringComparer.OrdinalIgnoreCase);
        foreach (var r in AppliedConflictResolutions)
        {
            if (string.IsNullOrWhiteSpace(r.ChosenSha256)) continue;
            if (!string.IsNullOrWhiteSpace(r.ConflictId)) merged.TryAdd(r.ConflictId!, r.ChosenSha256);
            if (!string.IsNullOrWhiteSpace(r.ResourceKey)) merged.TryAdd(r.ResourceKey!, r.ChosenSha256);
        }
        return merged;
    }

    public DeploymentPlan BuildPlan()
    {
        if (Profile is null) throw new InvalidOperationException("请先确认游戏与用户目录。");
        if (Inventory is null) throw new InvalidOperationException("请先完成只读盘点。");
        if (Packages.Count == 0) throw new InvalidOperationException("请先导入至少一个原包。");
        // 「模组」页生成的计划 = 已经装好的组件 + 这次勾选的组件。这样和「整合包」页规则一致：
        // 选定冲突版本时，落选旧副本所属的已装组件也在计划里，可以一起安全移出，不会被拦下。
        var chosen = new HashSet<string>(SelectedComponents, StringComparer.OrdinalIgnoreCase);
        var installedIds = InstalledComponentIds(Inventory);
        foreach (var component in Packages.SelectMany(p => p.Components))
            if (!component.IsLanguage && installedIds.Contains(component.ComponentId) &&
                !component.ComponentId.Contains("hybrid", StringComparison.OrdinalIgnoreCase))
                chosen.Add(component.ComponentId);
        var selection = new SelectionRequest
        {
            SelectedComponents = chosen,
            UseDefaultComponentsWhenEmpty = !SelectionExplicit && SelectedComponents.Count == 0,
            LanguageMode = LanguageMode,
            ConflictResolutions = MergedResolutions(),
            AllowProtectedOverride = ProtectedOverride,
            DafixConsent = DafixConsent,
            AllowDafixLoaderReplacement = AllowDafixLoader,
            HybridFontOutputPath = HybridOutputPath,
            HybridFontOutputSha256 = HybridOutputSha
        };
        Plan = new PlanBuilder().Build(Profile, Inventory, Packages, selection);

        SaveProfileState();
        Changed?.Invoke(this, EventArgs.Empty);
        return Plan;
    }

    public LanguageSwitchResult BuildLanguagePlan()
    {
        if (Profile is null || Inventory is null)
            throw new InvalidOperationException("请先完成路径确认与只读盘点。");
        var wantTianmiao = LanguageModeIds.TianmiaoComponentId(LanguageMode);
        var languageSource = wantTianmiao is not null
            ? Packages.FirstOrDefault(p => p.IsLanguagePackage && p.Components.Any(c => c.IsLanguage &&
                string.Equals(c.ComponentId, wantTianmiao, StringComparison.OrdinalIgnoreCase)))
            : Packages.FirstOrDefault(p => p.IsLanguagePackage &&
                p.Components.Any(c => c.IsLanguage &&
                                      c.RecipeId.StartsWith("3dm", StringComparison.OrdinalIgnoreCase)));
        var service = new LanguageService(DataRoot);
        var result = service.Prepare(Profile, Inventory, languageSource, LanguageMode,
            ProtectedOverride, HybridOutputPath, HybridOutputSha);
        LastLanguageResult = result;
        Plan = result.Plan;

        Changed?.Invoke(this, EventArgs.Empty);
        return result;
    }

    public async Task<ApplyResult> ApplyPlanAsync(DeploymentPlan plan,
        IProgress<ProgressEvent>? progress = null, CancellationToken ct = default,
        bool waitForGameExit = false)
    {
        if (Profile is null) throw new InvalidOperationException("路径未确认。");
        if (IsApplying) throw new InvalidOperationException("有操作正在进行，请等待完成。");
        if (!ReferenceEquals(plan, Plan)) throw new InvalidOperationException("预览已失效，请重新生成。");
        IsApplying = true;
        Changed?.Invoke(this, EventArgs.Empty);
        try
        {
            var result = await Task.Run(() =>
            {
                var service = new TransactionService(DataRoot, ArchiveTool);
                var options = new ApplyOptions
                {
                    Progress = progress,
                    WaitForGameExit = waitForGameExit,
                    WaitTimeout = TimeSpan.FromMinutes(15),
                    CancellationToken = ct
                };
                return string.Equals(plan.Kind, "laa-4gb", StringComparison.OrdinalIgnoreCase)
                    ? service.ApplyLaa(plan, Profile, options)
                    : service.Apply(plan, Profile, options);
            }, ct).ConfigureAwait(false);
            if (result.Success && result.TransactionId is not null)
            {
                foreach (var conflict in plan.Conflicts.Where(c =>
                             !string.IsNullOrWhiteSpace(c.ChosenSha256)))
                {
                    var decision = new PackConflictResolution
                    {
                        ConflictId = conflict.ConflictId,
                        ResourceKey = conflict.ResourceKey,
                        Scope = conflict.Scope,
                        ChosenSha256 = conflict.ChosenSha256!,
                        Candidates = conflict.Candidates.Select(c => c.Sha256)
                            .Where(Hashing.IsHexSha256)
                            .Distinct(StringComparer.OrdinalIgnoreCase).ToList()
                    };
                    AppliedConflictResolutions.RemoveAll(r =>
                        (r.ResourceKey?.Equals(decision.ResourceKey, StringComparison.OrdinalIgnoreCase) ?? false) ||
                        (r.ConflictId?.Equals(decision.ConflictId, StringComparison.OrdinalIgnoreCase) ?? false));
                    AppliedConflictResolutions.Add(decision);
                }
                SaveProfileState();
                Plan = null;
                Resolutions.Clear();
                DafixConsent = false;
                AllowDafixLoader = false;
                ProtectedOverride = false;
                await ScanAsync(null, CancellationToken.None).ConfigureAwait(false);
            }
            return result;
        }
        finally
        {
            IsApplying = false;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    public async Task<ApplyResult> UndoAsync(string transactionId,
        IProgress<ProgressEvent>? progress = null, CancellationToken ct = default)
    {
        if (Profile is null) throw new InvalidOperationException("路径未确认。");
        IsApplying = true;
        try
        {
            var result = await Task.Run(() =>
            {
                var service = new TransactionService(DataRoot, ArchiveTool);
                return service.Undo(transactionId, Profile, new ApplyOptions { Progress = progress });
            }, ct).ConfigureAwait(false);
            if (result.Success) await ScanAsync(null, CancellationToken.None).ConfigureAwait(false);
            return result;
        }
        finally
        {
            IsApplying = false;
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    public UndoPreview PreviewUndo(string transactionId) =>
        new TransactionService(DataRoot, ArchiveTool).PreviewUndo(transactionId,
            Profile ?? throw new InvalidOperationException("路径未确认。"));

    public async Task<RecoveryResult> RecoverAsync()
    {
        var result = await Task.Run(() =>
            new TransactionService(DataRoot, ArchiveTool).Recover(Profile)).ConfigureAwait(false);
        if (result.Success && Profile is not null)
            await ScanAsync().ConfigureAwait(false);
        Changed?.Invoke(this, EventArgs.Empty);
        return result;
    }

    public List<TransactionRecord> Transactions() =>
        new TransactionService(DataRoot, ArchiveTool).List(Profile);

    public int PendingTransactionCount() => Transactions().Count(t =>
        t.Phase == TransactionPhase.RecoveryRequired ||
        (!t.CommitMarker && t.Phase != TransactionPhase.RolledBack));

    public async Task<RecoveryResult> RetryRecoveryAsync(string transactionId)
    {
        if (Profile is null) throw new InvalidOperationException("路径未确认。");
        var result = await Task.Run(() =>
            new TransactionService(DataRoot, ArchiveTool).RetryRecovery(transactionId, Profile));
        if (result.Success) await ScanAsync();
        Changed?.Invoke(this, EventArgs.Empty);
        return result;
    }

    private static List<string> ExpectedComponentIds(PackComponent component, PackSource source,
        PackDocument pack, string? packRoot)
    {
        var recipe = component.RecipeId.ToLowerInvariant();
        var stem = Path.GetFileNameWithoutExtension(source.FileName);
        switch (recipe)
        {
            case "tactics-base": return ["tactics-sp"];
            case "tactics-awakening": return ["tactics-ep1"];
            case "dafix-v1": return ["dafix"];
            case "generic-tree":
                return source.FileName.EndsWith(".override", StringComparison.OrdinalIgnoreCase)
                    ? ["override-" + SourceInspector.SanitizeId(stem), "generic-" + SourceInspector.SanitizeId(stem)]
                    : ["generic-" + SourceInspector.SanitizeId(stem)];
            case "dazip-addin":
                try
                {
                    if (packRoot is null || string.IsNullOrWhiteSpace(source.PayloadPath)) return [];
                    var path = Path.Combine(packRoot, source.PayloadPath);
                    if (!File.Exists(path)) return [];
                    using var zip = System.IO.Compression.ZipFile.OpenRead(path);
                    var entry = zip.Entries.FirstOrDefault(e =>
                        e.FullName.Equals("Manifest.xml", StringComparison.OrdinalIgnoreCase));
                    if (entry is null) return [];
                    using var reader = new StreamReader(entry.Open());
                    var text = reader.ReadToEnd();
                    return System.Text.RegularExpressions.Regex.Matches(text, "<AddInItem\\s+UID=\"([^\"]+)\"")
                        .Select(m => "dazip-" + SourceInspector.SanitizeId(m.Groups[1].Value))
                        .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                }
                catch { return []; }
            default: return [];
        }
    }

    /// <summary>组件 ID → 玩家认得的名字。</summary>
    public string ComponentName(string componentId)
    {
        var c = Packages.SelectMany(p => p.Components).FirstOrDefault(x =>
            string.Equals(x.ComponentId, componentId, StringComparison.OrdinalIgnoreCase));
        return Ui.ModName(DisplayNames.ResolveComponent(componentId, c?.RecipeId ?? "", c?.DisplayName ?? componentId));
    }

    private (InventorySnapshot? Inventory, PackImportResult? Pack, int Packages) _healthKey;
    private readonly Dictionary<string, int> _health = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 按实际安装记录及可用的整合包预设核对。负数表示无法校验。
    /// </summary>
    public int MissingFileCount(InstalledModView mod)
    {
        if (mod.MissingCount > 0) return mod.MissingCount;
        if (Profile is null || Inventory is null || !mod.Managed ||
            !mod.ModId.StartsWith("managed-", StringComparison.OrdinalIgnoreCase)) return 0;
        if (_healthKey != (Inventory, PackImport, Packages.Count))
        {
            _health.Clear();
            _healthKey = (Inventory, PackImport, Packages.Count);
        }
        var id = mod.ModId["managed-".Length..];
        if (_health.TryGetValue(id, out var cached)) return cached;
        var count = 0;
        try
        {
            var pack = PackImport?.Pack ?? (PackRoot is null ? null
                : new PackService(DataRoot, ArchiveTool, Settings.DownloadDirectory).LoadAndValidate(PackRoot, out _));
            List<ComponentDefinition> Find(IEnumerable<SourcePackage> packages) => packages
                .Where(p => p.Blockers.Count == 0).SelectMany(p => p.Components)
                .Where(c => string.Equals(c.ComponentId, id, StringComparison.OrdinalIgnoreCase) && c.Files.Count > 0)
                .ToList();
            // 以当前整合包里的版本为准；没有再看资料库。
            var candidates = Find(PackImport?.SourcePackages ?? []);
            if (candidates.Count == 0) candidates = Find(Packages);
            if (pack is not null && candidates.Count > 0)
                count = candidates.Min(c => ComponentHealth.MissingFiles(c, Profile, Inventory, pack.ConflictResolutions).Count);
        }
        catch { count = -1; }
        return _health[id] = count;
    }

    /// <summary>管理器装进游戏、文件仍在的组件 ID。</summary>
    public static HashSet<string> InstalledComponentIds(InventorySnapshot inv)
    {
        var installed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in inv.Files.Where(f => f.IsManaged))
            foreach (var c in f.OwnedComponentIds) installed.Add(c);
        foreach (var m in inv.Mods.Where(m => m.Managed && !m.FilesMissing))
        {
            if (m.ModId.StartsWith("managed-", StringComparison.OrdinalIgnoreCase))
                installed.Add(m.ModId["managed-".Length..]);
            foreach (var k in m.AddInKeys) installed.Add("dazip-" + SourceInspector.SanitizeId(k.Uid));
        }
        installed.Remove("conflict-cleanup");
        return installed;
    }

    private HashSet<string> PackDefaultsPlusInstalled(PackDocument pack, InventorySnapshot inv)
    {
        var installed = InstalledComponentIds(inv);
        var selected = new HashSet<string>(pack.Components.Where(c => c.DefaultSelected || !c.Optional)
            .Select(c => c.ComponentId), StringComparer.OrdinalIgnoreCase);
        foreach (var component in pack.Components)
        {
            if (component.RecipeId.StartsWith("3dm", StringComparison.OrdinalIgnoreCase) ||
                component.RecipeId == "dao-hybrid-font") continue; // 语言由下拉框决定
            var source = pack.Sources.FirstOrDefault(s =>
                string.Equals(s.SourceId, component.SourceId, StringComparison.OrdinalIgnoreCase));
            if (source is null) continue;
            var library = Packages.FirstOrDefault(p =>
                string.Equals(p.SourceSha256, source.Sha256, StringComparison.OrdinalIgnoreCase));
            // 资料库里没有这个原包（例如大文件本次没重新识别）时，按配方直接推算已安装组件的 ID，
            // 不必为此重新解包/计算 1.5GB 的高清材质。
            var ids = library is not null
                ? PackService.MapRecipeToSourceComponents(component, library)
                : ExpectedComponentIds(component, source, pack, PackRoot);
            if (ids.Any(installed.Contains)) selected.Add(component.ComponentId);
        }
        return selected;
    }

    public async Task<PackImportResult?> ImportPackAsync(string packFolder, string? languageOverride,
        IProgress<ProgressEvent>? progress = null, CancellationToken ct = default)
    {
        if (Profile is null || Inventory is null) throw new InvalidOperationException("请先扫描本机环境。");
        if (PackRoot is not null && !string.Equals(PackRoot, packFolder, StringComparison.OrdinalIgnoreCase))
        {
            PackSelectedComponents = null;
            PackSourceOverrides.Clear();
            DafixConsent = AllowDafixLoader = ProtectedOverride = false;
        }
        InvalidatePreview();
        var revision = _previewRevision;
        PackRoot = packFolder;
        var service = new PackService(DataRoot, ArchiveTool, Settings.DownloadDirectory);
        // 第一次打开（或重新导入）整合包时，勾选 = 作者默认 + 已经装在游戏里的组件，
        // 这样列表反映的是“现在装了什么”，玩家不会以为之前装的东西没了。
        if (PackSelectedComponents is null)
        {
            try
            {
                var pack = service.LoadAndValidate(packFolder, out _);
                var selected = PackDefaultsPlusInstalled(pack, Inventory);
                if (selected.Count > 0) PackSelectedComponents = selected;
            }
            catch { /* 读取失败就沿用作者默认，Import 会给出正式错误 */ }
        }
        var result = await Task.Run(() => service.Import(PackRoot, Profile, Inventory,
            additionalSearchRoots: new[] { Settings.DownloadDirectory ?? "", Path.GetDirectoryName(PackRoot) ?? "" }
                .Where(Directory.Exists),
            explicitSources: PackSourceOverrides,
            selectedComponents: PackSelectedComponents,
            languageModeOverride: languageOverride,
            conflictOverrides: Resolutions,
            allowProtectedOverride: ProtectedOverride,
            dafixConsent: DafixConsent,
            allowDafixLoaderReplacement: AllowDafixLoader,
            hybridOutputPath: HybridOutputPath,
            hybridOutputSha256: HybridOutputSha, progress: progress, ct: ct), ct).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        if (revision != _previewRevision) throw new OperationCanceledException("预览已更新，请重新选择。");
        PackImport = result;
        if (result.SelectedComponents.Count > 0 || PackSelectedComponents is not null)
            PackSelectedComponents = new HashSet<string>(result.SelectedComponents,
                StringComparer.OrdinalIgnoreCase);
        foreach (var source in result.SourcePackages)
        {
            var existing = Packages.FirstOrDefault(p =>
                string.Equals(p.SourceSha256, source.SourceSha256, StringComparison.OrdinalIgnoreCase));
            if (existing is null) Packages.Add(source);
            else
            {
                existing.LicenseNote = source.LicenseNote;
                existing.SourceUrl = source.SourceUrl;
                existing.IsRedistributable = source.IsRedistributable;
            }
        }
        if (result.Plan is not null && result.Errors.Count == 0 && result.MissingSources.Count == 0)
        {
            Plan = result.Plan;

        }
        SaveProfileState();
        Changed?.Invoke(this, EventArgs.Empty);
        return result;
    }

    public PackExportResult ExportPack(string outputDir, bool offline, bool redistributionConfirmed,
        string licenseNote)
    {
        if (Profile is null) throw new InvalidOperationException("路径未确认。");
        var entries = new List<PackExportEntry>();
        foreach (var package in Packages)
        {
            var ids = package.Components.Select(c => c.ComponentId)
                .Where(id => SelectedComponents.Contains(id)).ToList();
            if (LanguageMode is LanguageMode.ThreeDmBilingual or LanguageMode.ThreeDmHybrid)
                ids.AddRange(package.Components.Where(c => c.IsLanguage &&
                        c.RecipeId.StartsWith("3dm", StringComparison.OrdinalIgnoreCase))
                    .Select(c => c.ComponentId));
            if (LanguageModeIds.TianmiaoComponentId(LanguageMode) is { } tm)
                ids.AddRange(package.Components.Where(c => c.IsLanguage &&
                        string.Equals(c.ComponentId, tm, StringComparison.OrdinalIgnoreCase))
                    .Select(c => c.ComponentId));
            ids = ids.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            // Add only declared transitive dependencies of explicitly selected components.
            var queue = new Queue<string>(ids);
            while (queue.Count > 0)
            {
                var id = queue.Dequeue();
                var component = package.Components.FirstOrDefault(c =>
                    c.ComponentId.Equals(id, StringComparison.OrdinalIgnoreCase));
                if (component is null) continue;
                foreach (var req in component.Requires)
                {
                    if (package.Components.Any(c => c.ComponentId.Equals(req, StringComparison.OrdinalIgnoreCase)) &&
                        !ids.Contains(req, StringComparer.OrdinalIgnoreCase))
                    {
                        ids.Add(req);
                        queue.Enqueue(req);
                    }
                }
            }
            if (ids.Count == 0) continue;
            entries.Add(new PackExportEntry
            {
                Source = package,
                ComponentIds = ids,
                AllowRedistribution = package.IsRedistributable,
                LicenseNote = package.LicenseNote,
                SourceUrl = package.SourceUrl,
                Version = "1.0"
            });
        }
        var resolutions = AppliedConflictResolutions
            .Select(CloneConflictResolution)
            .Where(r => !string.IsNullOrWhiteSpace(r.ChosenSha256)).ToList();
        foreach (var kv in Resolutions)
        {
            var conflict = Plan?.Conflicts.FirstOrDefault(c =>
                c.ConflictId.Equals(kv.Key, StringComparison.OrdinalIgnoreCase) ||
                c.ResourceKey.Equals(kv.Key, StringComparison.OrdinalIgnoreCase));
            var existing = resolutions.FirstOrDefault(r =>
                (r.ConflictId?.Equals(kv.Key, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (r.ResourceKey?.Equals(kv.Key, StringComparison.OrdinalIgnoreCase) ?? false));
            var item = new PackConflictResolution
            {
                ConflictId = conflict?.ConflictId ?? existing?.ConflictId ?? kv.Key,
                ResourceKey = conflict?.ResourceKey ?? existing?.ResourceKey ?? kv.Key,
                Scope = conflict?.Scope ?? existing?.Scope,
                ChosenSha256 = kv.Value,
                Candidates = conflict?.Candidates.Select(c => c.Sha256).Where(Hashing.IsHexSha256)
                    .Distinct(StringComparer.OrdinalIgnoreCase).ToList()
                    ?? existing?.Candidates.ToList() ?? []
            };
            if (existing is not null) resolutions.Remove(existing);
            resolutions.Add(item);
        }
        return new PackService(DataRoot, ArchiveTool).Export(new PackExportRequest
        {
            OutputDirectory = outputDir,
            PackId = "dao-profile-" + DateTime.Now.ToString("yyyyMMdd-HHmm"),
            Version = "1.0",
            Distribution = offline ? "offline" : "manifest-only",
            Profile = Profile,
            LanguageMode = LanguageModeIds.ToId(LanguageMode),
            SelectedComponentIds = SelectedComponents.ToList(),
            ConflictResolutions = resolutions,
            Entries = entries
        });
    }

    public LaaInspection InspectLaa() =>
        new LaaService(Profile ?? throw new InvalidOperationException("路径未确认。")).Inspect();

    public LaaService CreateLaaService(LaaVerificationCatalog? catalog = null,
        ILaaPatchToolRunner? runner = null) =>
        new(Profile ?? throw new InvalidOperationException("路径未确认。"), catalog, runner);

    public void SetPlan(DeploymentPlan plan)
    {
        Plan = plan;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public LaunchResult LaunchGame(bool highlighter)
    {
        var options = new LaunchOptions
        {
            SteamExePath = Settings.SteamExePath ?? AppPaths.FindSteamExe(Discovery?.SteamPath),
            EnableHighlighter = highlighter,
            HighlighterPath = Settings.HighlighterPath,
            HighlighterSha256 = Settings.HighlighterSha256
        };
        DisplayNote = PrepareDisplay();
        var result = new LaunchService().Launch(options);
        if (DisplayNote.Length > 0) result.Message += "\n\n" + DisplayNote;
        return result;
    }

    /// <summary>启动前自动画面检查的结果说明；没有改动时为空。</summary>
    public string DisplayNote { get; private set; } = "";

    public IAppCompatLayerStore DpiStore { get; set; } = new WindowsAppCompatLayerStore();

    public GameDpiCompat DpiCompat() => new(
        Path.Combine((Profile ?? throw new InvalidOperationException("路径未确认。")).GameRoot, "bin_ship", "DAOrigins.exe"),
        DataRoot, DpiStore);

    /// <summary>按当前屏幕写入画面设置，并记住以后自动检查。返回是否有改动。</summary>
    public bool ApplyAutoDisplay()
    {
        var profile = Profile ?? throw new InvalidOperationException("路径未确认。");
        var screen = DisplaySettingsDialog.ScreenResolution();
        var changed = AutoDisplay.Apply(profile.UserRoot, DataRoot, screen.Width, screen.Height, DpiCompat());
        if (Settings.AutoDisplay != true)
        {
            Settings.AutoDisplay = true;
            SaveSettings();
        }
        return changed;
    }

    private string PrepareDisplay()
    {
        // 游戏运行中不写：游戏退出时会用自己的设置覆盖文件。
        if (Settings.AutoDisplay != true || Profile is null || new WindowsGameProcessProbe().IsGameRunning()) return "";
        try
        {
            if (!ApplyAutoDisplay()) return "";
            var screen = DisplaySettingsDialog.ScreenResolution();
            return Ui.F("游戏画面已自动匹配屏幕：{0}×{1}。", screen.Width, screen.Height);
        }
        catch (Exception ex)
        {
            // 画面设置失败不应该拦住启动。
            return Ui.T("画面设置没有写入：") + ex.Message;
        }
    }

    public string ExportDiagnostics(string targetFile)
    {
        FileSystemUtil.AtomicWriteText(targetFile,DiagnosticPreview());
        return targetFile;
    }

    public string CompatibilitySummary()
    {
        var ready = Ui.T("已检测");
        var unknown = Ui.T("待核对");
        string Present(bool ok) => ok ? ready : unknown;
        var lines = new List<string>{
            Environment.OSVersion.VersionString + " / " + System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture,
            ".NET " + Environment.Version + "  ·  7-Zip " + SevenZipVersion,
            "Steam  " + Present(File.Exists(Settings.SteamExePath)),
            Ui.T("游戏目录") + "  " + Present(Profile != null && new PathDiscovery().ValidateGameRoot(Profile.GameRoot).Valid),
            Ui.T("用户数据") + "  " + Present(Profile != null && new PathDiscovery().ValidateUserRoot(Profile.UserRoot).Valid)
        };
        if(Profile != null)
        {
            foreach(var (key,dir) in new[]{("GAME",Profile.GameRoot),("USER",Profile.UserRoot),("DATA",DataRoot)})
            {
                try
                {
                    var drive = new DriveInfo(Path.GetPathRoot(dir)!);
                    lines.Add($"{key}  {drive.AvailableFreeSpace / 1048576:N0} MiB " + Ui.T("可用空间"));
                }
                catch { lines.Add(key+"  "+unknown); }
            }
        }
        if (Inventory is {} inv)
        {
            lines.Add("LAA  " + inv.Laf.Status + "   DAFix  " + inv.Dafix.Status);
            lines.Add(Ui.F("{0} 个冲突，{1} 个已管理模组有缺件或改动",inv.ResourceCollisions.Count,
                inv.Mods.Count(m=>m.Managed && (m.FilesMissing || m.ChangedCount>0))));
        }
        lines.Add(Ui.T(new WindowsGameProcessProbe().IsGameRunning() ? "游戏运行中，退出后再安装。" : "未发现运行中的游戏。"));
        lines.Add(Ui.T("只读检查。写入权限和可用空间会在应用时再次检查。"));
        return string.Join(Environment.NewLine,lines);
    }

    public string DiagnosticPreview()
    {
        if (Profile is null) throw new InvalidOperationException("路径未确认。");
        var recorder = new DiagnosticRecorder(Profile);
        var inv = Inventory;
        if (inv is not null)
        {
            recorder.Add("SCAN_SUMMARY",
                $"AddIn {inv.AddIns.Count} 条；资源 {inv.Files.Count} 个；模组视图 {inv.Mods.Count} 个；语言：{inv.Language.DisplayName}。",
                "scan");
            foreach (var warning in inv.Warnings)
                recorder.Add("SCAN_WARNING", warning, "scan", severity: "warning");
        }
        foreach (var tx in Transactions())
            recorder.Add("TRANSACTION", $"事务 {tx.TransactionId} 阶段 {tx.Phase}，提交={tx.CommitMarker}。",
                "history", transactionId: tx.TransactionId);
        recorder.Add("RUNTIME", CompatibilitySummary(),"environment");
        return recorder.ToJson();
    }

    public async Task<ApplyResult> ToggleAddInsAsync(IEnumerable<AddInKey> keys, bool enable)
    {
        if (Profile is null || Inventory is null) throw new InvalidOperationException("请先扫描。");
        var plan = new AddInToggleService().BuildTogglePlan(Profile, Inventory, keys, enable);
        Plan = plan;
        return await ApplyPlanAsync(plan).ConfigureAwait(false);
    }

    public string? ExtractPackZip(string zipPath)
    {
        if (!File.Exists(zipPath)) return null;
        var dest = Path.Combine(DataRoot, "cache", "packs", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dest);
        using (var source = ArchiveService.Open(zipPath, ArchiveTool))
        {
            var extracted = source.EnsureExtractedAsync(Path.Combine(DataRoot, "cache", "packs-temp"), null)
                .GetAwaiter().GetResult();
            foreach (var member in source.Members)
            {
                var target = Core.Security.SafePath.CombineUnderRoot(dest, member.Path);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(Path.Combine(extracted, member.Path.Replace('/', Path.DirectorySeparatorChar)),
                    target, overwrite: true);
            }
        }
        var root = dest;
        if (!File.Exists(Path.Combine(root, "pack.json")))
        {
            var nested = Directory.EnumerateFiles(root, "pack.json", SearchOption.AllDirectories)
                .OrderBy(p => p.Length).FirstOrDefault();
            if (nested is null) throw new InvalidDataException("压缩包根目录没有 pack.json。");
            root = Path.GetDirectoryName(nested)!;
        }
        return root;
    }
}
