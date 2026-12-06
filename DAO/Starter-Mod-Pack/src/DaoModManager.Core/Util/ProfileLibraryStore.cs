using DaoModManager.Core.Models;
using DaoModManager.Core.Sharing;

namespace DaoModManager.Core.Util;

public sealed class ProfileLibraryState
{
    public int SchemaVersion { get; set; } = 1;
    /// <summary>
    /// 原包识别规则的版本。规则修过之后（比如 DAFix 识别），旧版本保存的识别结果作废，重新识别。
    /// </summary>
    public const int CurrentSourcesVersion = 2;
    public int SourcesVersion { get; set; }
    public string ProfileKey { get; set; } = "";
    public List<SourcePackage> Sources { get; set; } = new();
    public List<string> SelectedComponents { get; set; } = new();
    public Dictionary<string, string> ConflictResolutions { get; set; } =
        new(StringComparer.OrdinalIgnoreCase);
    public string LanguageMode { get; set; } = LanguageModeIds.KeepExisting;
    public bool SelectionExplicit { get; set; }
    public string? PackRoot { get; set; }
    public List<string> PackSelectedComponents { get; set; } = new();
    public string? HybridOutputPath { get; set; }
    public string? HybridOutputSha256 { get; set; }
    public List<PackConflictResolution> AppliedConflictResolutions { get; set; } = new();
    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Restart-durable source library and selection state, scoped to the actual GAME/USER root
/// pair. Source file contents are never copied here; only local path references and hashes.
/// </summary>
public sealed class ProfileLibraryStore
{
    private readonly string _dataRoot;
    public ProfileLibraryStore(string dataRoot) => _dataRoot = dataRoot;

    public ProfileLibraryState Load(AppProfile profile)
    {
        var key = ProfileScope.ComputeKey(profile);
        var path = AppPaths.ProfileLibraryFile(_dataRoot, key);
        if (!File.Exists(path)) return new ProfileLibraryState { ProfileKey = key };
        try
        {
            var state = FileSystemUtil.ReadJson<ProfileLibraryState>(path) ?? new ProfileLibraryState();
            if (!string.Equals(state.ProfileKey, key, StringComparison.OrdinalIgnoreCase))
                return new ProfileLibraryState { ProfileKey = key };
            state.Sources ??= new List<SourcePackage>();
            state.SelectedComponents ??= new List<string>();
            state.ConflictResolutions ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            state.PackSelectedComponents ??= new List<string>();
            state.AppliedConflictResolutions ??= new List<PackConflictResolution>();
            if (state.SourcesVersion != ProfileLibraryState.CurrentSourcesVersion)
            {
                // 旧识别结果可能把模组归错类（例如 DAFix 被当成普通 override），全部重新识别。
                state.Sources.Clear();
                state.SelectedComponents.Clear();
                state.PackSelectedComponents.Clear();
                state.SelectionExplicit = false;
                state.SourcesVersion = ProfileLibraryState.CurrentSourcesVersion;
            }
            return state;
        }
        catch
        {
            return new ProfileLibraryState { ProfileKey = key };
        }
    }

    public void Save(AppProfile profile, ProfileLibraryState state)
    {
        var key = ProfileScope.ComputeKey(profile);
        state.ProfileKey = key;
        state.SourcesVersion = ProfileLibraryState.CurrentSourcesVersion;
        state.UpdatedUtc = DateTime.UtcNow;
        Directory.CreateDirectory(AppPaths.LibraryRoot(_dataRoot));
        FileSystemUtil.AtomicJson(AppPaths.ProfileLibraryFile(_dataRoot, key), state);
    }
}
