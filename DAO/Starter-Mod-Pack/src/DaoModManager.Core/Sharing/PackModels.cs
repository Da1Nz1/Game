using System.Text.Json.Serialization;

namespace DaoModManager.Core.Sharing;

public sealed class PackDocument
{
    public int SchemaVersion { get; set; } = 2;
    public string PackId { get; set; } = "";
    public string Version { get; set; } = "1.0";
    public string Distribution { get; set; } = "manifest-only";
    public PackGame Game { get; set; } = new();
    public List<PackSource> Sources { get; set; } = new();
    public List<PackComponent> Components { get; set; } = new();
    public List<PackConflictResolution> ConflictResolutions { get; set; } = new();
    public PackLanguageGroup LanguageGroup { get; set; } = new();
    public PackAdvancedOptions AdvancedOptions { get; set; } = new();
}

public sealed class PackAdvancedOptions
{
    public List<PackAdvancedOption> Items { get; set; } = new();
}

public sealed class PackAdvancedOption
{
    public string Id { get; set; } = "";
    public string Mode { get; set; } = "guidance-only";
    public string DisplayName { get; set; } = "";
    public string SourceUrl { get; set; } = "";
    public string VerificationNote { get; set; } = "";
    public string GuidanceFile { get; set; } = "";
    public bool RequiresLocalExe { get; set; } = true;
    public bool CanBeTriggeredByPack { get; set; }
}

public sealed class PackGame
{
    public int AppId { get; set; } = 47810;
}

public sealed class PackSource
{
    public string SourceId { get; set; } = "";
    public string Version { get; set; } = "1.0";
    public string FileName { get; set; } = "";
    public string Sha256 { get; set; } = "";
    public string? SourceUrl { get; set; }
    public string Availability { get; set; } = "user-supplied";
    public string? PayloadPath { get; set; }
    public string? LicenseNote { get; set; }
    public bool RedistributionConfirmed { get; set; }
}

public sealed class PackComponent
{
    public string ComponentId { get; set; } = "";
    public string? SourceId { get; set; }
    public string DisplayName { get; set; } = "";
    public string RecipeId { get; set; } = "";
    public List<string> Requires { get; set; } = new();
    public bool Optional { get; set; }
    public bool DefaultSelected { get; set; }
    /// <summary>One short player-facing line shown next to the checkbox (display only).</summary>
    public string? Description { get; set; }
    /// <summary>同一组的组件只能选一个（例如男 / 女战斗待机动作）。</summary>
    public string? ExclusiveGroup { get; set; }
    public PackBuildInput? BuildInput { get; set; }
}

public sealed class PackBuildInput
{
    public string? Erf { get; set; }
    public string? Gfx { get; set; }
    public string? Ttf { get; set; }
    public string? BuilderId { get; set; }
    public string? ExpectedBuilderSha256 { get; set; }
}

public sealed class PackLanguageGroup
{
    public string Default { get; set; } = "keep-existing";
    public bool Exclusive { get; set; } = true;
    public List<PackLanguageOption> Options { get; set; } = new();
}

public sealed class PackLanguageOption
{
    public string Id { get; set; } = "";
    public List<string> Components { get; set; } = new();
    public string? Mode { get; set; }
}

public sealed class PackConflictResolution
{
    public string? ConflictId { get; set; }
    public string? ResourceKey { get; set; }
    public string? Scope { get; set; }
    public string ChosenSha256 { get; set; } = "";
    public List<string> Candidates { get; set; } = new();
}

public sealed class PackMissingSource
{
    public string SourceId { get; set; } = "";
    public string FileName { get; set; } = "";
    public string ExpectedSha256 { get; set; } = "";
    public string Availability { get; set; } = "";
    public string Instructions { get; set; } = "";
    public List<string> TriedPaths { get; set; } = new();
    public string Reason { get; set; } = "";
    /// <summary>Download page declared by the pack author (untrusted; shown and confirmed before opening).</summary>
    public string? SourceUrl { get; set; }
}

public sealed class PackImportResult
{
    public PackDocument? Pack { get; set; }
    public string PackRoot { get; set; } = "";
    public List<PackMissingSource> MissingSources { get; set; } = new();
    public List<string> Warnings { get; set; } = new();
    public List<string> Errors { get; set; } = new();
    public Dictionary<string, string> ResolvedSources { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public List<Models.SourcePackage> SourcePackages { get; set; } = new();
    public Models.DeploymentPlan? Plan { get; set; }
    public List<string> SelectedComponents { get; set; } = new();
    public string LanguageMode { get; set; } = "keep-existing";
    public List<string> LanguageCleanupTransactionIds { get; set; } = new();
    public bool CanApply => Plan is not null && MissingSources.Count == 0 && Plan.Blockers.Count == 0;
}

public sealed class PackExportEntry
{
    public Models.SourcePackage Source { get; set; } = new();
    public List<string> ComponentIds { get; set; } = new();
    public bool AllowRedistribution { get; set; }
    public string? LicenseNote { get; set; }
    public string? SourceUrl { get; set; }
    public string? Version { get; set; }
}

public sealed class PackExportRequest
{
    public string OutputDirectory { get; set; } = "";
    public string PackId { get; set; } = "";
    public string Version { get; set; } = "1.0";
    public string Distribution { get; set; } = "manifest-only";
    public List<PackExportEntry> Entries { get; set; } = new();
    public string LanguageMode { get; set; } = "keep-existing";
    public List<string> SelectedComponentIds { get; set; } = new();
    public List<PackConflictResolution> ConflictResolutions { get; set; } = new();
    public string? Title { get; set; }
    public string? Description { get; set; }
    public Models.AppProfile? Profile { get; set; }
}

public sealed class PackExportResult
{
    public bool Success { get; set; }
    public string OutputDirectory { get; set; } = "";
    public string? PackJsonPath { get; set; }
    public List<string> EmbeddedSources { get; set; } = new();
    public List<string> ReferencedOnlySources { get; set; } = new();
    public List<string> Warnings { get; set; } = new();
    public string? ErrorCode { get; set; }
    public string? Message { get; set; }
}
