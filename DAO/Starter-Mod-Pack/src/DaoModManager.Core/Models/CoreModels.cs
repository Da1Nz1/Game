using System.Text.Json.Serialization;
using System.Xml.Linq;
using DaoModManager.Core.Advanced;
using DaoModManager.Core.Archives;

namespace DaoModManager.Core.Models;

public enum RootKind
{
    User,
    Game
}

public enum FileAction
{
    Add,
    Replace,
    Remove,
    NoOp
}

public enum SourceFormat
{
    Dazip,
    LegacyOverride,
    Zip,
    SevenZip,
    Rar,
    Folder,
    Unknown
}

public enum ComponentScope
{
    Core,
    SinglePlayer,
    Awakening,
    Game,
    Language,
    Dafix
}

public enum LanguageMode
{
    KeepExisting,
    English,
    Tianmiao,
    ThreeDmBilingual,
    ThreeDmHybrid,
    // Appended at the end on purpose: UI combo boxes use the enum value as the item index.
    TianmiaoBilingual,
    TianmiaoFont
}

public static class LanguageModeIds
{
    public const string KeepExisting = "keep-existing";
    public const string English = "english";
    public const string Tianmiao = "tianmiao";
    public const string ThreeDmBilingual = "3dm-bilingual";
    public const string ThreeDmHybrid = "3dm-hybrid";
    public const string TianmiaoBilingual = "tianmiao-bilingual";
    public const string TianmiaoFont = "tianmiao-font";

    /// <summary>All modes in UI order (index == enum value).</summary>
    public static readonly LanguageMode[] UiOrder =
    [
        LanguageMode.KeepExisting, LanguageMode.English, LanguageMode.Tianmiao,
        LanguageMode.ThreeDmBilingual, LanguageMode.ThreeDmHybrid,
        LanguageMode.TianmiaoBilingual, LanguageMode.TianmiaoFont
    ];

    /// <summary>Tianmiao 1.05 packages that the manager deploys itself (not the old EXE).</summary>
    public static bool IsTianmiaoPackage(LanguageMode mode) =>
        mode is LanguageMode.TianmiaoBilingual or LanguageMode.TianmiaoFont;

    /// <summary>Component id that a Tianmiao 1.05 mode deploys.</summary>
    public static string? TianmiaoComponentId(LanguageMode mode) => mode switch
    {
        LanguageMode.TianmiaoBilingual => "tianmiao-bilingual",
        LanguageMode.TianmiaoFont => "tianmiao-font",
        _ => null
    };

    public static string ToId(LanguageMode mode) => mode switch
    {
        LanguageMode.KeepExisting => KeepExisting,
        LanguageMode.English => English,
        LanguageMode.Tianmiao => Tianmiao,
        LanguageMode.ThreeDmBilingual => ThreeDmBilingual,
        LanguageMode.ThreeDmHybrid => ThreeDmHybrid,
        LanguageMode.TianmiaoBilingual => TianmiaoBilingual,
        LanguageMode.TianmiaoFont => TianmiaoFont,
        _ => KeepExisting
    };

    public static LanguageMode Parse(string? id) => id?.Trim().ToLowerInvariant() switch
    {
        English => LanguageMode.English,
        Tianmiao => LanguageMode.Tianmiao,
        ThreeDmBilingual => LanguageMode.ThreeDmBilingual,
        ThreeDmHybrid => LanguageMode.ThreeDmHybrid,
        TianmiaoBilingual => LanguageMode.TianmiaoBilingual,
        TianmiaoFont => LanguageMode.TianmiaoFont,
        _ => LanguageMode.KeepExisting
    };

    public static string DisplayName(LanguageMode mode) => mode switch
    {
        LanguageMode.KeepExisting => "保留当前语言",
        LanguageMode.English => "原版英文",
        LanguageMode.Tianmiao => "天邈中文（手动引导）",
        LanguageMode.ThreeDmBilingual => "3DM 中英双语",
        LanguageMode.ThreeDmHybrid => "3DM 双语 + 混合字体",
        LanguageMode.TianmiaoBilingual => "天邈1.05 中英对照（霞鹜文楷）",
        LanguageMode.TianmiaoFont => "天邈1.05 精修中文（霞鹜文楷）",
        _ => "保留当前语言"
    };
}

public sealed class AppProfile
{
    public string ProfileId { get; set; } = "local";
    public string GameRoot { get; set; } = "";
    public string UserRoot { get; set; } = "";
    public string SteamPath { get; set; } = "";
    public string? ArchiveToolPath { get; set; }
    public List<string> ProtectedRelativeRoots { get; set; } = new();
    public List<string> ProtectedResourceNames { get; set; } = new();
    public string? DownloadDirectory { get; set; }
    public string? HighlighterPath { get; set; }
    public string? HighlighterSha256 { get; set; }
    public string? PythonPath { get; set; }
    public string? HybridBuilderPath { get; set; }
    public string? HybridBuilderSha256 { get; set; }
    public string DataRoot { get; set; } = "";
}

public sealed class AppSettings
{
    public int SchemaVersion { get; set; } = 1;
    public string? GameRoot { get; set; }
    public string? UserRoot { get; set; }
    public string? SteamExePath { get; set; }
    public string? ArchiveToolPath { get; set; }
    public string? DownloadDirectory { get; set; }
    public string? HighlighterPath { get; set; }
    public string? HighlighterSha256 { get; set; }
    public bool HighlighterEnabled { get; set; }
    /// <summary>The player confirmed the auxiliary tool is the mouse side-button build.</summary>
    public bool HighlighterSideButtonConfirmed { get; set; }
    /// <summary>Player-selected FtG UI configurator. Opened only after explicit confirmation.</summary>
    public string? FtgConfiguratorPath { get; set; }
    public string? FtgConfiguratorSha256 { get; set; }
    public string? PythonPath { get; set; }
    public string? HybridBuilderPath { get; set; }
    public string? HybridBuilderSha256 { get; set; }
    public string DataRoot { get; set; } = "";
    public string LanguageMode { get; set; } = LanguageModeIds.KeepExisting;
    /// <summary>Manager UI culture. Separate from the game translation mode.</summary>
    public string UiCulture { get; set; } = "zh-CN";
    public bool ShowAdvanced { get; set; }
    /// <summary>true：从管理器启动游戏前自动匹配屏幕；false：玩家自己设定；null：还没选过。</summary>
    public bool? AutoDisplay { get; set; }
    public string? PendingPackRoot { get; set; }
    public List<string> ProtectedResourceNames { get; set; } = new();
}

public sealed class PathCandidate
{
    public string Path { get; set; } = "";
    public bool IsValid { get; set; }
    public string Evidence { get; set; } = "";
    public string Source { get; set; } = "";
    public bool IsSelected { get; set; }
}

public sealed class PathDiscoveryResult
{
    public List<PathCandidate> GameCandidates { get; set; } = new();
    public List<PathCandidate> UserCandidates { get; set; } = new();
    public string? SteamPath { get; set; }
    public List<string> Libraries { get; set; } = new();
    public List<string> Warnings { get; set; } = new();
}

public sealed class AddInKey : IEquatable<AddInKey>
{
    public string Uid { get; set; } = "";
    public string ExtendedModuleUid { get; set; } = "";

    public AddInKey() { }
    public AddInKey(string uid, string extendedModuleUid)
    {
        Uid = uid ?? "";
        ExtendedModuleUid = extendedModuleUid ?? "";
    }

    [JsonIgnore]
    public string Display => $"{Uid} / {(string.IsNullOrEmpty(ExtendedModuleUid) ? "（空战役键）" : ExtendedModuleUid)}";

    public bool Equals(AddInKey? other) =>
        other is not null &&
        string.Equals(Uid, other.Uid, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(ExtendedModuleUid, other.ExtendedModuleUid, StringComparison.OrdinalIgnoreCase);

    public override bool Equals(object? obj) => Equals(obj as AddInKey);
    public override int GetHashCode() => HashCode.Combine(
        Uid.ToUpperInvariant(), ExtendedModuleUid.ToUpperInvariant());
    public override string ToString() => Display;
}

public sealed class AddInEntry
{
    public AddInKey Key { get; set; } = new();
    public string Name { get; set; } = "";
    public bool Enabled { get; set; }
    public string? State { get; set; }
    public string? Priority { get; set; }
    public string? Format { get; set; }
    public bool FilesPresent { get; set; }
    public bool IsOfficialDlc { get; set; }
    public bool SeenEnabledInLog { get; set; }
    public bool IsManaged { get; set; }
    public string? ManagerComponentId { get; set; }
    public string Status { get; set; } = "";
    public string? RegistrationXml { get; set; }
    public string? SourceUid { get; set; }
    public string? Error { get; set; }
}

public sealed class InventoryFile
{
    public RootKind Root { get; set; }
    public string RelativePath { get; set; } = "";
    public long Length { get; set; }
    public string? Sha256 { get; set; }
    public bool IsProtected { get; set; }
    public bool IsOfficial { get; set; }
    public bool IsManaged { get; set; }
    public string? OwnerComponentId { get; set; }
    public List<string> OwnedComponentIds { get; set; } = new();
    public List<string> OwnedTransactionIds { get; set; } = new();
    public DateTime LastWriteUtc { get; set; }
}

public sealed class InstalledModView
{
    public string ModId { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Status { get; set; } = "";
    public bool Enabled { get; set; }
    public bool FilesMissing { get; set; }
    public int MissingCount { get; set; }
    public int ChangedCount { get; set; }
    public bool Managed { get; set; }
    public bool Manual { get; set; }
    public bool IsOfficial { get; set; }
    public string? SourceSha256 { get; set; }
    public List<AddInKey> AddInKeys { get; set; } = new();
    public List<string> RelativePaths { get; set; } = new();
    public string? Detail { get; set; }
}

public sealed class ConflictCandidate
{
    public string Path { get; set; } = "";
    public string Sha256 { get; set; } = "";
    public string SourceId { get; set; } = "";
    public string ComponentId { get; set; } = "";
    public bool IsInstalled { get; set; }
    public long Length { get; set; }
}

public sealed class PlanConflict
{
    public string ConflictId { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Scope { get; set; } = "";
    public string ResourceKey { get; set; } = "";
    public string? RelativePath { get; set; }
    public List<ConflictCandidate> Candidates { get; set; } = new();
    public bool PriorityKnown { get; set; }
    public string PriorityEvidence { get; set; } = "";
    public string? Decision { get; set; }
    public string? ChosenSha256 { get; set; }
    public bool Blocking { get; set; }
    public bool AllowProtectedOverride { get; set; }
    public string Message { get; set; } = "";
}

public sealed class PlanBlocker
{
    public string Code { get; set; } = "";
    public string Message { get; set; } = "";
    public string? RelativePath { get; set; }
    public string? ConflictId { get; set; }
    public bool CanOverride { get; set; }
    public string? Details { get; set; }
}

public sealed class SourceFileMapping
{
    public string SourceMember { get; set; } = "";
    public RootKind Root { get; set; }
    public string RelativeTarget { get; set; } = "";
    public long Length { get; set; }
    public string? Sha256 { get; set; }
    public bool IsExecutableLike { get; set; }
}

public sealed class ComponentDefinition
{
    public string ComponentId { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string SourceId { get; set; } = "";
    public string RecipeId { get; set; } = "";
    public ComponentScope Scope { get; set; } = ComponentScope.Core;
    public bool Optional { get; set; }
    public bool DefaultSelected { get; set; } = true;
    public List<string> Requires { get; set; } = new();
    public List<SourceFileMapping> Files { get; set; } = new();
    public List<AddInRegistration> AddIns { get; set; } = new();
    public string? Group { get; set; }
    public string? Note { get; set; }
    public bool IsLanguage { get; set; }
    public bool AutomaticDeployment { get; set; } = true;
    public bool RequiresExplicitConsent { get; set; }
}

public sealed class AddInRegistration
{
    public AddInKey Key { get; set; } = new();
    public string Name { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public string? State { get; set; }
    public string? Priority { get; set; }
    public string? Format { get; set; }
    public string RegistrationXml { get; set; } = "";
    public string SourceId { get; set; } = "";
}

public sealed class SourcePackage
{
    public string SourceId { get; set; } = "";
    public string SourceSha256 { get; set; } = "";
    public SourceFormat Format { get; set; }
    public string DisplayName { get; set; } = "";
    public string SourcePath { get; set; } = "";
    public string AdapterVersion { get; set; } = "1.0";
    public List<string> ArchiveEntries { get; set; } = new();
    public List<ComponentDefinition> Components { get; set; } = new();
    public List<PlanBlocker> Blockers { get; set; } = new();
    public List<PlanConflict> DiscoveryConflicts { get; set; } = new();
    public List<string> Warnings { get; set; } = new();
    public bool IsDafix { get; set; }
    public bool IsLanguagePackage { get; set; }
    public bool IsTacticsPackage { get; set; }
    public bool IsFolder { get; set; }
    public long TotalBytes { get; set; }
    public bool IsRedistributable { get; set; }
    public string? LicenseNote { get; set; }
    public string? SourceUrl { get; set; }
    public bool HasAbsolutePathLeak { get; set; }

    [JsonIgnore]
    public ArchiveSource? Archive { get; set; }
}

public sealed class ArchiveMember
{
    public string Path { get; set; } = "";
    public long Length { get; set; }
    public string? Crc32 { get; set; }
    public bool IsDirectory { get; set; }
    public bool IsSymlink { get; set; }
    public uint? ExternalAttributes { get; set; }
}

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum TransactionPhase
{
    Preparing,
    BackedUp,
    Staged,
    Applying,
    XmlApplying,
    Verifying,
    Committed,
    RollingBack,
    RolledBack,
    RecoveryRequired,
    Failed
}

public sealed class FileOperation
{
    public string OperationId { get; set; } = "";
    public RootKind Root { get; set; }
    public string RelativePath { get; set; } = "";
    public FileAction Action { get; set; }
    public string? BeforeSha256 { get; set; }
    public string? AfterSha256 { get; set; }
    public string? SourceId { get; set; }
    public string? SourcePath { get; set; }
    public string? SourceMember { get; set; }
    public string? ComponentId { get; set; }
    public long Length { get; set; }
    public bool PreexistingIdentical { get; set; }
    public bool Protected { get; set; }
    /// <summary>This operation intentionally supersedes the previous owner of the target;
    /// the pre-transaction ownership is still kept in the undo snapshot.</summary>
    public bool SupersedesOwnership { get; set; }
    public string? Note { get; set; }
}

public sealed class XmlOperation
{
    public string OperationId { get; set; } = "";
    public AddInKey Key { get; set; } = new();
    public string TargetRelativePath { get; set; } = "Settings/AddIns.xml";
    public bool BeforeExists { get; set; }
    public bool BeforeEnabled { get; set; }
    public bool AfterExists { get; set; } = true;
    public bool AfterEnabled { get; set; } = true;
    public string? RegistrationXml { get; set; }
    public string? SourceId { get; set; }
    public string? ComponentId { get; set; }
    public string? Note { get; set; }
}

public sealed class XmlFileProjection
{
    public string RelativePath { get; set; } = "Settings/AddIns.xml";
    public bool FileExists { get; set; }
    public string? BeforeSha256 { get; set; }
    public string? ProjectedAfterSha256 { get; set; }
    public string? ProjectedAfterBase64 { get; set; }
    public bool Changed { get; set; }
    public bool Delete { get; set; }
}

public sealed class DeploymentPlan
{
    public string PlanId { get; set; } = Guid.NewGuid().ToString("N");
    public string ProfileId { get; set; } = "local";
    public string PlanFingerprint { get; set; } = "";
    public string Kind { get; set; } = "install";
    public string Title { get; set; } = "";
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public List<string> SourceHashes { get; set; } = new();
    public List<FileOperation> FileOps { get; set; } = new();
    public List<XmlOperation> XmlOps { get; set; } = new();
    public List<XmlFileProjection> XmlFiles { get; set; } = new();
    public List<PlanConflict> Conflicts { get; set; } = new();
    public List<PlanBlocker> Blockers { get; set; } = new();
    public Dictionary<string, long> BytesRequiredByVolume { get; set; } = new();
    public List<string> SelectedComponents { get; set; } = new();
    public string LanguageMode { get; set; } = LanguageModeIds.KeepExisting;
    public string? LanguageBuildOutputSource { get; set; }
    public List<string> Notes { get; set; } = new();
    public List<string> NonDeployable { get; set; } = new();
    public bool RequiresDafixConsent { get; set; }
    public bool RequiresProtectedOverride { get; set; }
    public LaaBuildVerification? LaaVerification { get; set; }

    [JsonIgnore]
    public bool HasBlockers => Blockers.Any(b => b.Code != "RESOURCE_ORDER_UNKNOWN") ||
                               Conflicts.Any(c => c.Blocking && string.IsNullOrEmpty(c.ChosenSha256));

    [JsonIgnore]
    public bool IsIntegrityCheckOnly => Kind is "install" or "share-language" or "language-switch" &&
        FileOps.Count > 0 && FileOps.All(op => op.Action == FileAction.NoOp) && XmlFiles.All(xml => !xml.Changed);

    [JsonIgnore]
    public long TotalBytes => FileOps.Where(o => o.Action is FileAction.Add or FileAction.Replace)
                                     .Sum(o => o.Length);
}

public sealed class TransactionOperationLog
{
    public string OperationId { get; set; } = "";
    public string Stage { get; set; } = "";
    public string Result { get; set; } = "";
    public DateTime Utc { get; set; } = DateTime.UtcNow;
    public string? ExpectedSha256 { get; set; }
    public string? ActualSha256 { get; set; }
    public string? Message { get; set; }
}

public sealed class BackupRecord
{
    public string OperationId { get; set; } = "";
    public RootKind Root { get; set; }
    public string RelativePath { get; set; } = "";
    public string? BackupRelativePath { get; set; }
    public string? OriginalSha256 { get; set; }
    public bool Existed { get; set; }
    public long Length { get; set; }
    public bool Verified { get; set; }
}

public sealed class TransactionRecord
{
    public string TransactionId { get; set; } = Guid.NewGuid().ToString("N");
    public string ProfileKey { get; set; } = "";
    public string PlanId { get; set; } = "";
    public string PlanFingerprint { get; set; } = "";
    public DeploymentPlan? Plan { get; set; }
    public TransactionPhase Phase { get; set; } = TransactionPhase.Preparing;
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
    public List<TransactionOperationLog> Log { get; set; } = new();
    public List<BackupRecord> Backups { get; set; } = new();
    public Dictionary<string, string?> AppliedHashes { get; set; } = new();
    public string? XmlAfterSha256 { get; set; }
    public string? ErrorCode { get; set; }
    public string? ErrorMessage { get; set; }
    public bool CommitMarker { get; set; }
    public string? RecoveryMessage { get; set; }
    public string? GameRoot { get; set; }
    public string? UserRoot { get; set; }
    public List<string> CreatedDirectories { get; set; } = new();
    public string? UndoOfTransactionId { get; set; }
    public bool MetadataFinalized { get; set; }
    public bool UndoOwnershipRestored { get; set; }
    public List<OwnershipSnapshotEntry> OwnershipBefore { get; set; } = new();
}

public sealed class OwnershipRecord
{
    /// <summary>
    /// Stable hash of the actual GAME/USER root pair. Empty only for 1.0.0 legacy records.
    /// </summary>
    public string ProfileKey { get; set; } = "";
    public string RootPath { get; set; } = "";
    public RootKind Root { get; set; }
    public string RelativePath { get; set; } = "";
    public string? BaselineSha256 { get; set; }
    public string? CurrentSha256 { get; set; }
    public bool Preexisting { get; set; }
    public List<string> ComponentIds { get; set; } = new();
    public List<string> TransactionIds { get; set; } = new();
    public List<string> XmlKeys { get; set; } = new();
    public string? BackupReference { get; set; }
    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
}

public sealed class OwnershipSnapshotEntry
{
    public RootKind Root { get; set; }
    public string RelativePath { get; set; } = "";
    public OwnershipRecord? Record { get; set; }
}

public sealed class InventorySnapshot
{
    public string SnapshotId { get; set; } = Guid.NewGuid().ToString("N");
    public DateTime ScannedUtc { get; set; } = DateTime.UtcNow;
    public AppProfile Profile { get; set; } = new();
    public string ProfileKey { get; set; } = "";
    public int LegacyOwnershipCount { get; set; }
    public List<AddInEntry> AddIns { get; set; } = new();
    public List<InventoryFile> Files { get; set; } = new();
    public List<InstalledModView> Mods { get; set; } = new();
    public List<PlanConflict> ResourceCollisions { get; set; } = new();
    public List<string> Warnings { get; set; } = new();
    public string? AddInsSha256 { get; set; }
    public string? AddInsRawPath { get; set; }
    public LafStatus Laf { get; set; } = new();
    public DafixStatus Dafix { get; set; } = new();
    public LanguageStatus Language { get; set; } = new();
    public List<TransactionRecord> RecoverableTransactions { get; set; } = new();
    public List<string> ProtectedResourceNames { get; set; } = new();
    public List<string> ProtectedRelativePaths { get; set; } = new();

    public AddInEntry? FindAddIn(AddInKey key) => AddIns.FirstOrDefault(a => a.Key.Equals(key));
}

public sealed class LafStatus
{
    public string Status { get; set; } = "unknown";
    public bool? LargeAddressAware { get; set; }
    public string Evidence { get; set; } = "";
    public string? Sha256 { get; set; }
    public string? FileVersion { get; set; }
    public string? ProductVersion { get; set; }
    public uint? PeTimestamp { get; set; }
    public string? BuildId { get; set; }
    public long Length { get; set; }
    public bool SteamVerified { get; set; }
    public string VerificationEvidence { get; set; } = "";
}

public sealed class DafixStatus
{
    public string Status { get; set; } = "not-found";
    public bool AsiPresent { get; set; }
    public bool DinputPresent { get; set; }
    public bool IniPresent { get; set; }
    public bool LogPresent { get; set; }
    public string? VersionFromLog { get; set; }
    public bool HistoricalLoaded { get; set; }
    public string Evidence { get; set; } = "";
    public List<string> Files { get; set; } = new();
}

public sealed class LanguageStatus
{
    public LanguageMode Current { get; set; } = LanguageMode.KeepExisting;
    public string DisplayName { get; set; } = "未识别 / 保留当前";
    public bool UnknownOrMixed { get; set; }
    public bool Managed { get; set; }
    public List<string> Evidence { get; set; } = new();
    public List<string> CandidateFiles { get; set; } = new();
    public List<PlanConflict> Collisions { get; set; } = new();
    public bool ManualTianmiao { get; set; }
}

public sealed class SelectionRequest
{
    public HashSet<string> SelectedComponents { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>
    /// True only for the first/default choice. An explicit empty selection from the UI or a
    /// preset must not silently fall back to package defaults.
    /// </summary>
    public bool UseDefaultComponentsWhenEmpty { get; set; } = true;
    public LanguageMode LanguageMode { get; set; } = LanguageMode.KeepExisting;
    public Dictionary<string, string> ConflictResolutions { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public bool AllowProtectedOverride { get; set; }
    public bool DafixConsent { get; set; }
    public bool AllowDafixLoaderReplacement { get; set; }
    public string? HybridFontOutputPath { get; set; }
    public string? HybridFontOutputSha256 { get; set; }
    public bool ExcludeNonSelectedLanguage { get; set; } = true;
}

public sealed class ApplyOptions
{
    public bool WaitForGameExit { get; set; }
    public TimeSpan WaitTimeout { get; set; } = TimeSpan.FromMinutes(10);
    public bool AllowRecoveryRequiredOverwrite { get; set; }
    public string? UndoOfTransactionId { get; set; }
    public CancellationToken CancellationToken { get; set; }
    public IProgress<ProgressEvent>? Progress { get; set; }
}

public sealed class ProgressEvent
{
    public string Stage { get; set; } = "";
    public string Message { get; set; } = "";
    public int Percent { get; set; }
    public long BytesDone { get; set; }
    public long BytesTotal { get; set; }
}

public sealed class ApplyResult
{
    public bool Success { get; set; }
    public string? TransactionId { get; set; }
    public string? ErrorCode { get; set; }
    public string? Message { get; set; }
    public bool RecoveryRequired { get; set; }
    public List<string> AffectedFiles { get; set; } = new();
}

public sealed class UndoPreview
{
    public string TransactionId { get; set; } = "";
    public List<FileOperation> ReverseOps { get; set; } = new();
    public List<PlanBlocker> Blockers { get; set; } = new();
    public List<string> ExternalChanges { get; set; } = new();
    public bool CanUndo => Blockers.Count == 0;
}

public sealed class RecoveryResult
{
    public bool Success { get; set; }
    public List<string> ProcessedTransactions { get; set; } = new();
    public List<string> Messages { get; set; } = new();
    public List<string> RecoveryRequiredFiles { get; set; } = new();
    public string? ErrorCode { get; set; }
}

public sealed class DiagnosticEvent
{
    public DateTime Utc { get; set; } = DateTime.UtcNow;
    public string? TransactionId { get; set; }
    public string Stage { get; set; } = "";
    public string? RelativePath { get; set; }
    public string Code { get; set; } = "";
    public string? ExpectedSha256 { get; set; }
    public string? ActualSha256 { get; set; }
    public string MessageZh { get; set; } = "";
    public string Severity { get; set; } = "info";
}

public sealed class HybridFontRequest
{
    public string ErfPath { get; set; } = "";
    public string OriginalGfxPath { get; set; } = "";
    public string TtfPath { get; set; } = "";
    public string BuilderPath { get; set; } = "";
    public string PythonPath { get; set; } = "";
    public string? BuilderSha256 { get; set; }
    public string? PrebuiltOutputPath { get; set; }
    public string? PrebuiltOutputSha256 { get; set; }
    public string OutputFileName { get; set; } = "fonts_en-us.gfx";
}

public sealed class HybridFontResult
{
    public bool Success { get; set; }
    public string? OutputPath { get; set; }
    public string? OutputSha256 { get; set; }
    public long OutputLength { get; set; }
    public string? ErrorCode { get; set; }
    public string? Message { get; set; }
    public List<string> InputHashes { get; set; } = new();
    public List<string> LogLines { get; set; } = new();
}
