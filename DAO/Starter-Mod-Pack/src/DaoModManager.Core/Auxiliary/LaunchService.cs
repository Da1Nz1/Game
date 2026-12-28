using System.Diagnostics;
using DaoModManager.Core.Models;
using DaoModManager.Core.Util;

namespace DaoModManager.Core.Auxiliary;

public sealed class LaunchOptions
{
    public string? SteamExePath { get; set; }
    public bool EnableHighlighter { get; set; }
    public string? HighlighterPath { get; set; }
    public string? HighlighterSha256 { get; set; }
    public int AppId { get; set; } = 47810;
}

public sealed class LaunchResult
{
    public bool Success { get; set; }
    public string? ErrorCode { get; set; }
    public string? Message { get; set; }
    public List<int> StartedProcessIds { get; set; } = new();
    public List<string> Commands { get; set; } = new();
}

public interface IProcessLauncher
{
    int Start(string executable, IReadOnlyList<string> arguments, string workingDirectory);
}

public sealed class ShellProcessLauncher : IProcessLauncher
{
    public int Start(string executable, IReadOnlyList<string> arguments, string workingDirectory)
    {
        var psi = new ProcessStartInfo
        {
            FileName = executable,
            UseShellExecute = false,
            WorkingDirectory = workingDirectory,
            CreateNoWindow = false
        };
        foreach (var a in arguments) psi.ArgumentList.Add(a);
        var p = Process.Start(psi) ?? throw new InvalidOperationException("进程未启动。");
        return p.Id;
    }
}

public sealed class LaunchService
{
    private readonly IProcessLauncher _launcher;
    public LaunchService(IProcessLauncher? launcher = null) => _launcher = launcher ?? new ShellProcessLauncher();

    public LaunchResult Launch(LaunchOptions options)
    {
        var result = new LaunchResult();
        if (options.AppId != Detection.PathDiscovery.DaoAppId)
        {
            result.ErrorCode="APP_ID_INVALID";
            result.Message="游戏编号与 Steam 终极版不符，未启动。";
            return result;
        }
        var steam = options.SteamExePath;
        if (string.IsNullOrWhiteSpace(steam) || !Path.IsPathFullyQualified(steam) ||
            !Path.GetFileName(steam).Equals("steam.exe",StringComparison.OrdinalIgnoreCase) || !File.Exists(steam))
        {
            result.ErrorCode = "STEAM_MISSING";
            result.Message = "未找到 steam.exe；请在设置中手动选择 Steam。";
            return result;
        }
        if (options.EnableHighlighter)
        {
            if (string.IsNullOrWhiteSpace(options.HighlighterPath) ||
                !Path.IsPathFullyQualified(options.HighlighterPath) ||
                !string.Equals(Path.GetExtension(options.HighlighterPath),".exe",StringComparison.OrdinalIgnoreCase) ||
                !File.Exists(options.HighlighterPath))
            {
                result.ErrorCode = "AUX_MISSING";
                result.Message = "辅助程序文件不存在；未启动游戏。";
                return result;
            }
            if (!Hashing.IsHexSha256(options.HighlighterSha256))
            {
                result.ErrorCode = "AUX_UNCONFIRMED";
                result.Message = "辅助程序未记录并确认 SHA-256；按默认安全策略不启动。";
                return result;
            }
            string actual;
            try { actual = Hashing.Sha256File(options.HighlighterPath); }
            catch (Exception ex) when(ex is IOException or UnauthorizedAccessException)
            {
                result.ErrorCode="AUX_READ_FAILED";
                result.Message="辅助程序当前无法读取，请检查权限和占用。";
                return result;
            }
            if (!string.Equals(actual, options.HighlighterSha256, StringComparison.OrdinalIgnoreCase))
            {
                result.ErrorCode = "AUX_HASH_MISMATCH";
                result.Message = "辅助程序哈希与已确认版本不同；未启动。";
                return result;
            }
            try
            {
                var auxPid = _launcher.Start(options.HighlighterPath, [], Path.GetDirectoryName(options.HighlighterPath)!);
                result.StartedProcessIds.Add(auxPid);
                result.Commands.Add($"{Path.GetFileName(options.HighlighterPath)}");
            }
            catch (Exception ex)
            {
                result.ErrorCode = "AUX_START_FAILED";
                result.Message = "辅助程序启动失败：" + ex.Message;
                return result;
            }
        }
        try
        {
            var pid = _launcher.Start(steam, ["-applaunch", options.AppId.ToString()],
                Path.GetDirectoryName(steam)!);
            result.StartedProcessIds.Add(pid);
            result.Commands.Add($"steam.exe -applaunch {options.AppId}");
            result.Success = true;
            result.Message = "已通过 Steam 普通入口请求启动；成功与否以 Steam 与游戏日志为准。";
            return result;
        }
        catch (Exception ex)
        {
            result.ErrorCode = "STEAM_START_FAILED";
            result.Message = "Steam 启动失败：" + ex.Message;
            return result;
        }
    }
}
