using DaoModManager.Core.Models;

namespace DaoModManager.Core.Advanced;

public sealed class LaaVerificationCatalog
{
    public int SchemaVersion { get; set; } = 1;
    public bool AllowAutoWriteWithoutSteamEvidence { get; set; }
    public List<LaaBuildVerification> Builds { get; set; } = new();
}

public sealed class LaaBuildVerification
{
    public string Id { get; set; } = "";
    public string Release { get; set; } = "";
    public string Build { get; set; } = "";
    public string? FileVersion { get; set; }
    public uint? PeTimestamp { get; set; }
    public long Length { get; set; }
    public string OriginalSha256 { get; set; } = "";
    public string PatchedSha256 { get; set; } = "";
    public bool SteamVerified { get; set; }
    public string Evidence { get; set; } = "";
    public string? SourceUrl { get; set; }
    public DateTime? VerifiedUtc { get; set; }
    /// <summary>
    /// Steam ships an encrypted DAOrigins.exe that cannot be LAA-patched in place. When true,
    /// OriginalSha256 is the community unencrypted EXE the player supplies, and the target may
    /// be any non-LAA DAOrigins.exe (it is backed up and restored by undo). The written bytes
    /// are still fixed to PatchedSha256.
    /// </summary>
    public bool AllowEncryptedSteamTarget { get; set; }

    public bool MatchesOriginal(LafStatus current) =>
        LargeAddressAwareMatches(current, false) &&
        string.Equals(OriginalSha256, current.Sha256, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(Build, current.BuildId, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(FileVersion ?? "", current.FileVersion ?? "", StringComparison.OrdinalIgnoreCase) &&
        (PeTimestamp is null || PeTimestamp == current.PeTimestamp) &&
        (Length == 0 || Length == current.Length);

    public bool MatchesPatchedFile(LafStatus patched) =>
        LargeAddressAwareMatches(patched, true) &&
        string.Equals(PatchedSha256, patched.Sha256, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(Build, patched.BuildId, StringComparison.OrdinalIgnoreCase);

    private static bool LargeAddressAwareMatches(LafStatus status, bool expected) =>
        status.LargeAddressAware == expected;
}

public sealed class LaaToolPatchRequest
{
    public string ToolPath { get; set; } = "";
    public string ConfirmedToolSha256 { get; set; } = "";
    public bool UserConfirmed { get; set; }
    public TimeSpan Timeout { get; set; } = TimeSpan.FromMinutes(10);
}

public sealed class LaaToolRunResult
{
    public int ExitCode { get; set; }
    public string StdOut { get; set; } = "";
    public string StdErr { get; set; } = "";
}

public interface ILaaPatchToolRunner
{
    LaaToolRunResult Run(string toolPath, string copyPath, TimeSpan timeout);
}

public sealed class ProcessLaaPatchToolRunner : ILaaPatchToolRunner
{
    public LaaToolRunResult Run(string toolPath, string copyPath, TimeSpan timeout)
    {
        var (code, stdout, stderr) = Util.ProcessUtil.Run(toolPath, [copyPath], timeout: timeout,
            maxOutputChars: 256_000);
        return new LaaToolRunResult { ExitCode = code, StdOut = stdout, StdErr = stderr };
    }
}

public sealed class LaaPreparationResult
{
    public bool Success { get; set; }
    public bool AlreadyEnabled { get; set; }
    public bool GuidanceOnly { get; set; }
    public string? ErrorCode { get; set; }
    public string? Message { get; set; }
    public DeploymentPlan? Plan { get; set; }
    public string? PreparedPath { get; set; }
    public string? OriginalSha256 { get; set; }
    public string? PatchedSha256 { get; set; }
    public string? ToolSha256 { get; set; }
    public LaaBuildVerification? Verification { get; set; }
    public List<string> Log { get; set; } = new();
}

public sealed class LaaInspection
{
    public LafStatus Current { get; set; } = new();
    public LaaBuildVerification? VerifiedOriginal { get; set; }
    public bool AlreadyEnabled => Current.LargeAddressAware == true;
    public bool CanAutoPatch => !AlreadyEnabled && VerifiedOriginal is { SteamVerified: true };
    /// <summary>Download page of the verified community unencrypted EXE (Steam path), if known.</summary>
    public string? SteamUnencryptedSourceUrl { get; set; }
    public string GuidanceCode { get; set; } = "";
    public string Guidance { get; set; } = "";
}
