using DaoModManager.Core.Util;
using Microsoft.Win32;

namespace DaoModManager.Core.Display;

/// <summary>Windows「兼容性 → 高 DPI」设置的读写口；测试时换成内存版，不碰真实注册表。</summary>
public interface IAppCompatLayerStore
{
    string? Get(string exePath);
    void Set(string exePath, string? value);
}

public sealed class WindowsAppCompatLayerStore : IAppCompatLayerStore
{
    private const string KeyPath = @"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers";

    public string? Get(string exePath)
    {
        using var key = Registry.CurrentUser.OpenSubKey(KeyPath);
        return key?.GetValue(exePath) as string;
    }

    public void Set(string exePath, string? value)
    {
        using var key = Registry.CurrentUser.CreateSubKey(KeyPath);
        if (value is null) key.DeleteValue(exePath, throwOnMissingValue: false);
        else key.SetValue(exePath, value, RegistryValueKind.String);
    }
}

/// <summary>
/// 等同于在 DAOrigins.exe 属性里勾选「替代高 DPI 缩放行为 → 应用程序」。
/// 游戏没有声明支持高分屏，Windows 缩放不是 100% 时会把整个窗口再放大一次，画面超出屏幕。
/// 只写当前 Windows 用户的一条设置，不改游戏文件；玩家原有的其他兼容选项保留。
/// </summary>
public sealed class GameDpiCompat
{
    private const string Aware = "HIGHDPIAWARE";
    private static readonly string[] ScalingTokens = [Aware, "DPIUNAWARE", "GDIDPISCALING"];
    private readonly string _exe;
    private readonly string _recordFile;
    private readonly IAppCompatLayerStore _store;

    public GameDpiCompat(string exePath, string dataRoot, IAppCompatLayerStore? store = null)
    {
        _exe = Path.GetFullPath(exePath);
        _store = store ?? new WindowsAppCompatLayerStore();
        _recordFile = Path.Combine(Path.GetFullPath(dataRoot), "display-backups",
            "dpi-" + Hashing.Sha256Text(_exe.ToLowerInvariant())[..12] + ".json");
    }

    public bool IsEnabled => IsOn(_store.Get(_exe));

    /// <summary>已经是开启状态（包括玩家自己设过）时什么都不做，返回 false。</summary>
    public bool Enable()
    {
        var before = _store.Get(_exe);
        if (IsOn(before)) return false;
        var after = Compose(Tokens(before).Append(Aware));
        FileSystemUtil.AtomicJson(_recordFile, new Record { Exe = _exe, Before = before, After = after });
        _store.Set(_exe, after);
        return true;
    }

    /// <summary>取消处理。期间没有别的改动时恢复成原来的值；否则只去掉高 DPI 这一项。</summary>
    public bool Disable()
    {
        var current = _store.Get(_exe);
        if (!IsOn(current)) return false;
        Record? record = null;
        try { record = FileSystemUtil.ReadJson<Record>(_recordFile); }
        catch (InvalidDataException) { /* 记录损坏时按“只去掉这一项”处理 */ }
        _store.Set(_exe, record is not null && record.After == current ? record.Before : Compose(Tokens(current)));
        if (File.Exists(_recordFile)) File.Delete(_recordFile);
        return true;
    }

    private static bool IsOn(string? value) =>
        value?.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains(Aware, StringComparer.OrdinalIgnoreCase) == true;

    private static IEnumerable<string> Tokens(string? value) =>
        (value ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .Where(t => t != "~" && !ScalingTokens.Contains(t, StringComparer.OrdinalIgnoreCase));

    private static string? Compose(IEnumerable<string> tokens)
    {
        var text = string.Join(' ', tokens);
        return text.Length == 0 ? null : "~ " + text;
    }

    private sealed class Record
    {
        public string Exe { get; set; } = "";
        public string? Before { get; set; }
        public string? After { get; set; }
    }
}

/// <summary>自动画面设置：窗口模式 + 屏幕分辨率 + 高 DPI 处理。已经一致时不写任何文件。</summary>
public static class AutoDisplay
{
    public static bool Apply(string userRoot, string dataRoot, int width, int height, GameDpiCompat dpi)
    {
        var now = GameDisplaySettings.Read(userRoot);
        var changed = false;
        if (!now.Matches(width, height))
        {
            GameDisplaySettings.Apply(userRoot, dataRoot, false, width, height);
            changed = true;
        }
        return dpi.Enable() || changed;
    }
}
