using DaoModManager.Core.Models;
using DaoModManager.Core.Util;

namespace DaoModManager.Core.Auxiliary;

public sealed class FtgConfiguratorOptions
{
    public string? ConfiguratorPath { get; set; }
    public string? ExpectedSha256 { get; set; }
    public string? UserRoot { get; set; }
    public bool PlayerConfirmedTool { get; set; }
    public bool ConfigAndDllBackedUp { get; set; }
}

public sealed class FtgConfiguratorResult
{
    public bool Success { get; set; }
    public string? ErrorCode { get; set; }
    public string? Message { get; set; }
    public string? ActualSha256 { get; set; }
    public int? ProcessId { get; set; }
}

/// <summary>
/// Opens only a player-chosen FtG UI configurator.  The manager never extracts or
/// auto-runs a program from a mod/pack, never edits FtG Config files itself and
/// never deletes the Config directory or DLLs.  Because the third-party tool may
/// write outside the manager's transaction boundary, the player must confirm the
/// tool and back up Config/DLLs first; otherwise the UI offers manual guidance.
/// </summary>
public sealed class FtgConfiguratorService
{
    /// <summary>整合包附带的 FtG UI Mod 2.1 配置器。哈希相同就不用玩家再确认来源。</summary>
    public const string BundledSha256 = "da409f52c2f581d85a4b8f1415b6b6280a4d1f23076d39ab0679900ee8833c34";

    private readonly IProcessLauncher _launcher;
    public FtgConfiguratorService(IProcessLauncher? launcher = null) =>
        _launcher = launcher ?? new ShellProcessLauncher();

    public FtgConfiguratorResult Open(FtgConfiguratorOptions options)
    {
        var result = new FtgConfiguratorResult();
        if (!options.PlayerConfirmedTool)
        {
            result.ErrorCode = "FTG_TOOL_UNCONFIRMED";
            result.Message = "需要你明确确认所选配置器的来源后才会打开。";
            return result;
        }
        if (!options.ConfigAndDllBackedUp)
        {
            result.ErrorCode = "FTG_BACKUP_UNCONFIRMED";
            result.Message = "请先自行备份 FtG 的 Config 目录与 DLL；管理器不会替你移动或删除它们。";
            return result;
        }
        var path = options.ConfiguratorPath?.Trim().Trim('"');
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            result.ErrorCode = "FTG_TOOL_MISSING";
            result.Message = "没有找到你选择的配置器。请重新选择，或按手动指引调整字号。";
            return result;
        }
        if (!string.Equals(Path.GetExtension(path), ".exe", StringComparison.OrdinalIgnoreCase))
        {
            result.ErrorCode = "FTG_TOOL_NOT_EXE";
            result.Message = "只允许打开你明确选择的 .exe 配置器。";
            return result;
        }
        result.ActualSha256 = Hashing.Sha256File(path);
        if (!string.IsNullOrWhiteSpace(options.ExpectedSha256) &&
            !string.Equals(result.ActualSha256, options.ExpectedSha256, StringComparison.OrdinalIgnoreCase))
        {
            result.ErrorCode = "FTG_TOOL_HASH_MISMATCH";
            result.Message = "配置器 SHA-256 与你确认过的版本不一致，未启动。";
            return result;
        }
        var working = options.UserRoot;
        if (string.IsNullOrWhiteSpace(working) || !Directory.Exists(working))
        {
            result.ErrorCode = "FTG_USER_ROOT_MISSING";
            result.Message = "当前用户数据目录未确认，无法可靠地把配置器指向本次安装。请使用手动指引。";
            return result;
        }
        try
        {
            result.ProcessId = _launcher.Start(path, Array.Empty<string>(), working);
            result.Success = true;
            result.Message =
                "配置器已打开。管理器只负责启动；若它不能确认当前 BioWare 用户目录，请关闭并按手动指引操作。" +
                " Config 目录与 DLL 未被管理器改动。";
            return result;
        }
        catch (Exception ex)
        {
            result.ErrorCode = "FTG_TOOL_LAUNCH_FAILED";
            result.Message = "配置器启动失败：" + ex.Message;
            return result;
        }
    }
}

public enum FtgFontPreset
{
    KeepExisting,
    RecommendedBilingual
}

public sealed class FtgFontPresetStatus
{
    public bool Available { get; set; }
    public string? VerifiedVersion { get; set; }
    public int NpcSubtitleSize { get; set; }
    public int PlayerOptionSize { get; set; }
    public string Message { get; set; } = "";
}

/// <summary>
/// Font presets are deliberately gated.  A recommended bilingual preset may only
/// be written after the exact FtG version, Config schema and write locations have
/// been verified and backed up through a transaction.  This build has no real
/// verified FtG 2.1 fixture, so it offers the configurator/manual route instead of
/// pretending to apply a preset.
/// </summary>
public sealed class FtgFontPresetService
{
    public bool HasVerifiedAdapter => false;

    public FtgFontPresetStatus Describe() => new()
    {
        Available = HasVerifiedAdapter,
        NpcSubtitleSize = 16,
        PlayerOptionSize = 16,
        Message = HasVerifiedAdapter
            ? "将按已验证版本写入 NPC 字幕 16、玩家选项 16，并随分辨率缩放。"
            : "建议先保留现有字号。想把字调大，装好后点「调整游戏字号」用 FtG 自带的配置工具改。"
    };

    public FtgFontPresetStatus Validate(FtgFontPreset preset) => new()
    {
        Available = preset == FtgFontPreset.KeepExisting || HasVerifiedAdapter,
        NpcSubtitleSize = 16,
        PlayerOptionSize = 16,
        Message = preset == FtgFontPreset.KeepExisting
            ? "保留 FtG 当前字号。"
            : "推荐双语字号（NPC 字幕 16 / 玩家选项 16，按分辨率缩放）需要已验证的版本与写入位置；当前仅提供配置器或手动指引。"
    };
}
