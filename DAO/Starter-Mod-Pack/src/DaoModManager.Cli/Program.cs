using System.Text;
using System.Text.Json;
using DaoModManager.Core.Archives;
using DaoModManager.Core.Detection;
using DaoModManager.Core.Language;
using DaoModManager.Core.Models;
using DaoModManager.Core.Planning;
using DaoModManager.Core.Scan;
using DaoModManager.Core.Security;
using DaoModManager.Core.Sharing;
using DaoModManager.Core.Sources;
using DaoModManager.Core.Transactions;
using DaoModManager.Core.Util;

Console.OutputEncoding = new UTF8Encoding(false);
Console.InputEncoding = new UTF8Encoding(false);

try
{
    return Run(args);
}
catch (Exception ex)
{
    Console.Error.WriteLine(JsonSerializer.Serialize(new
    {
        error = true,
        code = ex is PathSafetyException p ? p.Code : ex.GetType().Name,
        message = ex.Message
    }, JsonDefaults.CamelCase));
    return 10;
}

static int Run(string[] args)
{
    if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
    {
        Console.WriteLine("""
龙腾世纪：起源 中文模组管理器 CLI

命令：
  discover [--json]
  scan --game <GAME> --user <USER> [--data-root <DIR>] [--json]
  inspect --source <PATH> [--game .. --user ..] [--data-root ..] [--archive-tool ..] [--json]
  plan --source <PATH>... --game .. --user .. [--data-root ..] [--component ID]...
       [--language keep-existing|english|tianmiao|3dm-bilingual|3dm-hybrid|tianmiao-bilingual|tianmiao-font]
       [--resolution key=sha]... [--protected] [--dafix] [--allow-loader]
       [--hybrid-output PATH] [--out plan.json] [--json]
  apply --plan <plan.json> --game .. --user .. [--data-root ..] [--wait-game] [--json]
  recover --data-root <DIR> [--json]
  undo --transaction <ID> --game .. --user .. [--data-root ..] [--json]
  history --data-root <DIR> [--json]
  share-plan --pack <DIR> --game .. --user .. [--data-root ..] [--search DIR]...
             [--language ..] [--out plan.json] [--json]
  font-build --erf <ERF> --gfx <3DM_GFX> --ttf <TTF> --builder <PY> --builder-sha <SHA>
             --python <PYTHON> [--data-root ..] [--out-dir ..] [--json]
  diagnostics --data-root <DIR> --out <DIR> --game .. --user ..

开发/测试可设置 DAOMM_CRASH_AT=after_backup|before_first_replace|after_first_replace|
before_xml|after_xml|before_commit|after_commit 以验证恢复。
""");
        return 0;
    }
    var opt = new CliOptions(args.Skip(1).ToArray());
    return args[0].ToLowerInvariant() switch
    {
        "discover" => Discover(opt),
        "scan" => Scan(opt),
        "inspect" => Inspect(opt),
        "plan" => Plan(opt),
        "apply" => Apply(opt),
        "recover" => Recover(opt),
        "undo" => Undo(opt),
        "history" => History(opt),
        "share-plan" => SharePlan(opt),
        "font-build" => FontBuild(opt),
        "diagnostics" => Diagnostics(opt),
        _ => Error("UNKNOWN_COMMAND", $"未知命令：{args[0]}", 2)
    };
}

static int Discover(CliOptions o)
{
    var result = new PathDiscovery().Discover();
    Write(result, o.Json);
    return 0;
}

static int Scan(CliOptions o)
{
    var (profile, error) = ProfileFrom(o);
    if (error is not null) return error.Value;
    var scanner = new InventoryScanner(profile.DataRoot);
    var inv = scanner.Scan(profile);
    if (o.Json)
    {
        Write(inv, true);
    }
    else
    {
        Console.WriteLine($"游戏：{profile.GameRoot}");
        Console.WriteLine($"用户：{profile.UserRoot}");
        Console.WriteLine($"AddIn 条目：{inv.AddIns.Count}；已启用：{inv.AddIns.Count(a => a.Enabled && a.FilesPresent)}；文件缺失：{inv.AddIns.Count(a => !a.FilesPresent)}");
        foreach (var a in inv.AddIns)
            Console.WriteLine($"  [{a.Status}] {a.Key.Uid} / {a.Key.ExtendedModuleUid}  {a.Name}");
        Console.WriteLine($"LAA：{inv.Laf.Status}；DAFix：{inv.Dafix.Status}；语言：{inv.Language.DisplayName}");
        foreach (var m in inv.Mods) Console.WriteLine($"  模组 [{m.Status}] {m.DisplayName}");
        foreach (var w in inv.Warnings) Console.WriteLine($"  警告：{w}");
    }
    return 0;
}

static int Inspect(CliOptions o)
{
    var (profile, error) = ProfileFrom(o, requireRoots: false);
    if (error is not null) return error.Value;
    var source = o.Single("source") ?? throw new ArgumentException("--source 必须提供。");
    var inspector = new SourceInspector(profile.DataRoot);
    var package = inspector.InspectAsync(source, o.Get("archive-tool") ?? profile.ArchiveToolPath)
        .GetAwaiter().GetResult();
    if (o.Json) Write(package, true);
    else
    {
        Console.WriteLine($"{package.DisplayName}  格式={package.Format}  SHA-256={package.SourceSha256}");
        foreach (var c in package.Components)
        {
            Console.WriteLine($"  组件 {c.ComponentId}  {c.DisplayName}  文件={c.Files.Count}  注册={c.AddIns.Count}");
            foreach (var f in c.Files)
                Console.WriteLine($"    {f.Root}: {f.RelativeTarget}  <= {f.SourceMember}  ({f.Sha256?[..12]}…)");
        }
        foreach (var b in package.Blockers) Console.WriteLine($"  阻塞 [{b.Code}] {b.Message}");
        foreach (var w in package.Warnings) Console.WriteLine($"  提示：{w}");
    }
    return package.Components.Count == 0 || package.Blockers.Count > 0 ? 3 : 0;
}

static int Plan(CliOptions o)
{
    var (profile, error) = ProfileFrom(o);
    if (error is not null) return error.Value;
    var sources = o.All("source").ToList();
    if (sources.Count == 0) throw new ArgumentException("至少一个 --source。");
    var inv = new InventoryScanner(profile.DataRoot).Scan(profile);
    var inspector = new SourceInspector(profile.DataRoot);
    var packages = sources.Select(s => inspector.InspectAsync(s, profile.ArchiveToolPath)
        .GetAwaiter().GetResult()).ToList();
    var selection = new SelectionRequest
    {
        SelectedComponents = new HashSet<string>(o.All("component"), StringComparer.OrdinalIgnoreCase),
        LanguageMode = LanguageModeIds.Parse(o.Get("language")),
        AllowProtectedOverride = o.Has("protected"),
        DafixConsent = o.Has("dafix"),
        AllowDafixLoaderReplacement = o.Has("allow-loader"),
        HybridFontOutputPath = o.Get("hybrid-output")
    };
    if (selection.HybridFontOutputPath is not null)
        selection.HybridFontOutputSha256 = Hashing.Sha256File(selection.HybridFontOutputPath);
    foreach (var r in o.All("resolution"))
    {
        var idx = r.IndexOf('=');
        if (idx <= 0) throw new ArgumentException("--resolution 格式 key=sha256");
        selection.ConflictResolutions[r[..idx]] = r[(idx + 1)..];
    }
    var plan = new PlanBuilder().Build(profile, inv, packages, selection);
    if (o.Get("out") is { } outPath) FileSystemUtil.AtomicJson(outPath, plan);
    if (o.Json) Write(plan, true);
    else
    {
        Console.WriteLine($"计划 {plan.PlanId}  指纹 {plan.PlanFingerprint}");
        foreach (var op in plan.FileOps)
            Console.WriteLine($"  {op.Action,-7} {op.Root}/{op.RelativePath}  before={(op.BeforeSha256?[..8] ?? "-")} after={(op.AfterSha256?[..8] ?? "-")}");
        foreach (var c in plan.Conflicts)
            Console.WriteLine($"  冲突 [{c.Kind}] {c.ResourceKey}  {c.Message}");
        foreach (var b in plan.Blockers)
            Console.WriteLine($"  阻塞 [{b.Code}] {b.Message}");
        Console.WriteLine($"建议大小：{plan.TotalBytes} 字节；指纹={plan.PlanFingerprint[..12]}…");
    }
    return plan.Blockers.Count == 0 && !plan.Conflicts.Any(c => c.Blocking) ? 0 : 3;
}

static int Apply(CliOptions o)
{
    var (profile, error) = ProfileFrom(o);
    if (error is not null) return error.Value;
    var planPath = o.Single("plan") ?? throw new ArgumentException("--plan 必须提供。");
    var plan = FileSystemUtil.ReadJson<DeploymentPlan>(planPath) ??
               throw new InvalidDataException("计划文件为空。");
    var service = new TransactionService(profile.DataRoot, profile.ArchiveToolPath);
    var result = service.Apply(plan, profile, new ApplyOptions { WaitForGameExit = o.Has("wait-game") });
    Write(result, o.Json);
    if (result.Success) return 0;
    return result.RecoveryRequired ? 4 : 3;
}

static int Recover(CliOptions o)
{
    var dataRoot = o.Get("data-root") ?? AppPaths.DefaultDataRoot;
    var service = new TransactionService(dataRoot, o.Get("archive-tool"));
    var result = service.Recover();
    Write(result, o.Json);
    return result.Success ? 0 : 4;
}

static int Undo(CliOptions o)
{
    var (profile, error) = ProfileFrom(o);
    if (error is not null) return error.Value;
    var id = o.Single("transaction") ?? throw new ArgumentException("--transaction 必须提供。");
    var service = new TransactionService(profile.DataRoot, profile.ArchiveToolPath);
    var result = service.Undo(id, profile);
    Write(result, o.Json);
    return result.Success ? 0 : 4;
}

static int History(CliOptions o)
{
    var dataRoot = o.Get("data-root") ?? AppPaths.DefaultDataRoot;
    var service = new TransactionService(dataRoot);
    Write(service.List().Select(t => new
    {
        t.TransactionId, t.PlanId, Phase = t.Phase.ToString(), t.CreatedUtc, t.UpdatedUtc,
        t.CommitMarker, t.MetadataFinalized, Title = t.Plan?.Title, t.ErrorCode,
        t.UndoOfTransactionId
    }), o.Json);
    return 0;
}

static int SharePlan(CliOptions o)
{
    var (profile, error) = ProfileFrom(o);
    if (error is not null) return error.Value;
    var packRoot = o.Single("pack") ?? throw new ArgumentException("--pack 必须提供。");
    var inv = new InventoryScanner(profile.DataRoot).Scan(profile);
    var service = new PackService(profile.DataRoot, profile.ArchiveToolPath);
    var result = service.Import(packRoot, profile, inv,
        additionalSearchRoots: o.All("search").ToList().DefaultIfEmpty(Path.GetDirectoryName(packRoot)!).ToList(),
        languageModeOverride: o.Get("language"), dafixConsent: o.Has("dafix"),
        allowDafixLoaderReplacement: o.Has("allow-loader"));
    if (result.Plan is not null && o.Get("out") is { } outPath)
        FileSystemUtil.AtomicJson(outPath, result.Plan);
    if (o.Json) Write(result, true);
    else
    {
        foreach (var e in result.Errors) Console.WriteLine($"错误：{e}");
        foreach (var m in result.MissingSources)
            Console.WriteLine($"缺包：{m.SourceId} / {m.FileName} / {m.ExpectedSha256}\n  {m.Instructions}");
        if (result.Plan is not null)
        {
            foreach (var op in result.Plan.FileOps)
                Console.WriteLine($"  {op.Action,-7} {op.RelativePath}");
            foreach (var b in result.Plan.Blockers) Console.WriteLine($"  阻塞 [{b.Code}] {b.Message}");
        }
    }
    return result.CanApply ? 0 : 3;
}

static int FontBuild(CliOptions o)
{
    var dataRoot = o.Get("data-root") ?? AppPaths.DefaultDataRoot;
    var request = new HybridFontRequest
    {
        ErfPath = o.Single("erf") ?? "",
        OriginalGfxPath = o.Single("gfx") ?? "",
        TtfPath = o.Single("ttf") ?? "",
        BuilderPath = o.Single("builder") ?? "",
        BuilderSha256 = o.Get("builder-sha"),
        PythonPath = o.Single("python") ?? "",
        PrebuiltOutputPath = o.Get("prebuilt"),
        PrebuiltOutputSha256 = o.Get("prebuilt-sha")
    };
    var result = new HybridFontService(dataRoot).Build(request);
    Write(result, o.Json);
    return result.Success ? 0 : 3;
}

static int Diagnostics(CliOptions o)
{
    var (profile, error) = ProfileFrom(o);
    if (error is not null) return error.Value;
    var outDir = o.Single("out") ?? throw new ArgumentException("--out 必须提供。");
    Directory.CreateDirectory(outDir);
    var inv = new InventoryScanner(profile.DataRoot).Scan(profile);
    var diagnostics = new DiagnosticRecorder(profile);
    diagnostics.Add("SCAN_SUMMARY",
        $"AddIn {inv.AddIns.Count} 条，资源 {inv.Files.Count} 个，可恢复事务 {inv.RecoverableTransactions.Count} 个。",
        "scan");
    foreach (var w in inv.Warnings) diagnostics.Add("SCAN_WARNING", w, "scan", severity: "warning");
    var path = Path.Combine(outDir, $"dao-mm-diagnostics-{DateTime.UtcNow:yyyyMMdd-HHmmss}.json");
    diagnostics.WriteTo(path);
    Write(new { success = true, path, warnings = inv.Warnings }, o.Json);
    return 0;
}

static (AppProfile Profile, int? Error) ProfileFrom(CliOptions o, bool requireRoots = true)
{
    var dataRoot = Path.GetFullPath(o.Get("data-root") ?? AppPaths.DefaultDataRoot);
    AppPaths.EnsureDataDirectories(dataRoot);
    var game = o.Get("game") ?? "";
    var user = o.Get("user") ?? "";
    if (requireRoots)
    {
        if (string.IsNullOrWhiteSpace(game) || !Directory.Exists(game))
            return (new AppProfile(), Error("PATH_INVALID", "缺少有效的 --game。", 2));
        if (string.IsNullOrWhiteSpace(user) || !Directory.Exists(user))
            return (new AppProfile(), Error("PATH_INVALID", "缺少有效的 --user。", 2));
    }
    var tool = o.Get("archive-tool");
    if (string.IsNullOrWhiteSpace(tool)) tool = AppPaths.FindBundled7Zip();
    var profile = new AppProfile
    {
        ProfileId = "cli-local",
        GameRoot = Path.GetFullPath(game),
        UserRoot = Path.GetFullPath(user),
        DataRoot = dataRoot,
        ArchiveToolPath = string.IsNullOrWhiteSpace(tool) ? null : tool,
        DownloadDirectory = o.Get("downloads")
    };
    return (profile, null);
}

static void Write(object? value, bool json)
{
    if (!json && value is ApplyResult ar)
    {
        Console.WriteLine((ar.Success ? "成功：" : "失败：") + ar.Message);
        if (ar.TransactionId is not null) Console.WriteLine("事务：" + ar.TransactionId);
        if (ar.ErrorCode is not null) Console.WriteLine("代码：" + ar.ErrorCode);
        foreach (var f in ar.AffectedFiles) Console.WriteLine("文件：" + f);
        return;
    }
    if (!json && value is PackImportResult pir)
    {
        Write(pir, true);
        return;
    }
    Console.WriteLine(JsonSerializer.Serialize(value, JsonDefaults.CamelCase));
}

static int Error(string code, string message, int exitCode)
{
    Console.Error.WriteLine(JsonSerializer.Serialize(new { error = true, code, message }, JsonDefaults.CamelCase));
    return exitCode;
}

sealed class CliOptions
{
    private readonly Dictionary<string, List<string>> _values = new(StringComparer.OrdinalIgnoreCase);
    public bool Json { get; }

    public CliOptions(string[] args)
    {
        for (var i = 0; i < args.Length; i++)
        {
            var key = args[i];
            if (!key.StartsWith("--")) continue;
            key = key[2..];
            if (string.Equals(key, "json", StringComparison.OrdinalIgnoreCase))
            {
                Json = true;
                continue;
            }
            if (string.Equals(key, "wait-game", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(key, "protected", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(key, "dafix", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(key, "allow-loader", StringComparison.OrdinalIgnoreCase))
            {
                Add(key, "true");
                continue;
            }
            if (i + 1 >= args.Length || args[i + 1].StartsWith("--")) continue;
            Add(key, args[++i]);
        }
    }

    private void Add(string key, string value)
    {
        if (!_values.TryGetValue(key, out var list)) _values[key] = list = new List<string>();
        list.Add(value);
    }

    public string? Get(string key) => _values.TryGetValue(key, out var list) ? list.LastOrDefault() : null;
    public string? Single(string key) => Get(key);
    public IEnumerable<string> All(string key) => _values.TryGetValue(key, out var list) ? list : [];
    public bool Has(string key) => _values.ContainsKey(key);
}
