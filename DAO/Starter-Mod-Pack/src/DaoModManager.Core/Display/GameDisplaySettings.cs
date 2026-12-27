using System.Text;
using System.Text.RegularExpressions;

namespace DaoModManager.Core.Display;

/// <summary>
/// 游戏画面设置（Documents\BioWare\Dragon Age\Settings\DragonAge.ini 的 [VideoOptions]）。
/// 只改三项：FullScreen / ResolutionWidth / ResolutionHeight，其余行和编码原样保留。
/// 修改前把原文件备份到管理器数据目录，可随时恢复。
/// 背景：游戏第一次启动会生成“全屏 800×600”，在新显卡/高分辨率屏幕上常常白屏卡死；
/// 社区通行做法是窗口模式 + 屏幕分辨率，再由 DAFix 变成无边框。
/// </summary>
public sealed class GameDisplaySettings
{
    public bool Exists { get; init; }
    public bool? FullScreen { get; init; }
    public int? Width { get; init; }
    public int? Height { get; init; }
    public string IniPath { get; init; } = "";

    /// <summary>游戏首次启动生成的默认值（会白屏卡死的那种）或还没生成设置文件。</summary>
    public bool LooksLikeFirstRunDefault =>
        !Exists || (FullScreen != false && Width is null or 800 && Height is null or 600);

    public bool Matches(int width, int height) => Exists && FullScreen == false && Width == width && Height == height;

    public static string PathFor(string userRoot) => Path.Combine(userRoot, "Settings", "DragonAge.ini");

    public static GameDisplaySettings Read(string userRoot)
    {
        var path = PathFor(userRoot);
        if (!File.Exists(path)) return new GameDisplaySettings { Exists = false, IniPath = path };
        var (text, _) = ReadText(path);
        var section = VideoSection(text);
        return new GameDisplaySettings
        {
            Exists = true,
            IniPath = path,
            FullScreen = Int(section, "FullScreen") is int f ? f != 0 : null,
            Width = Int(section, "ResolutionWidth"),
            Height = Int(section, "ResolutionHeight")
        };
    }

    /// <summary>写入画面设置；返回备份文件路径（原文件不存在时为 null）。</summary>
    public static string? Apply(string userRoot, string dataRoot, bool fullScreen, int width, int height)
    {
        if (width < 640 || height < 480 || width > 16384 || height > 16384)
            throw new ArgumentOutOfRangeException(nameof(width), "分辨率不合理。");
        var path = PathFor(userRoot);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string? backup = null;
        string text;
        Encoding encoding;
        if (File.Exists(path))
        {
            var backupDir = Path.Combine(dataRoot, "display-backups");
            Directory.CreateDirectory(backupDir);
            backup = Path.Combine(backupDir, $"DragonAge.ini.{DateTime.Now:yyyyMMdd-HHmmss-fff}.bak");
            File.Copy(path, backup, overwrite: false);
            (text, encoding) = ReadText(path);
        }
        else
        {
            text = "";
            encoding = new UTF8Encoding(false);
        }
        var values = new (string Key, string Value)[]
        {
            ("FullScreen", fullScreen ? "1" : "0"),
            ("ResolutionWidth", width.ToString()),
            ("ResolutionHeight", height.ToString())
        };
        text = SetValues(text, values);
        var temp = path + ".tmp";
        File.WriteAllText(temp, text, encoding);
        File.Move(temp, path, overwrite: true);
        return backup;
    }

    private static string SetValues(string text, (string Key, string Value)[] values)
    {
        var newline = text.Contains("\r\n") ? "\r\n" : text.Length == 0 ? "\r\n" : "\n";
        var lines = text.Length == 0 ? new List<string>() : text.Split(newline).ToList();
        var start = lines.FindIndex(l => l.Trim().Equals("[VideoOptions]", StringComparison.OrdinalIgnoreCase));
        if (start < 0)
        {
            if (lines.Count > 0 && lines[^1].Length > 0) lines.Add("");
            lines.Add("[VideoOptions]");
            start = lines.Count - 1;
        }
        var end = lines.FindIndex(start + 1, l => l.TrimStart().StartsWith('['));
        if (end < 0) end = lines.Count;
        foreach (var (key, value) in values)
        {
            var idx = -1;
            for (var i = start + 1; i < end; i++)
                if (Regex.IsMatch(lines[i], "^\\s*" + key + "\\s*=", RegexOptions.IgnoreCase)) { idx = i; break; }
            if (idx >= 0) lines[idx] = key + "=" + value;
            else { lines.Insert(end, key + "=" + value); end++; }
        }
        return string.Join(newline, lines);
    }

    private static (string Text, Encoding Encoding) ReadText(string path)
    {
        var bytes = File.ReadAllBytes(path);
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            return (Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2), new UnicodeEncoding(false, true));
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            return (Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3), new UTF8Encoding(true));
        return (Encoding.UTF8.GetString(bytes), new UTF8Encoding(false));
    }

    private static string VideoSection(string text)
    {
        var m = Regex.Match(text, @"^\s*\[VideoOptions\]\s*$(.*?)(?=^\s*\[|\z)",
            RegexOptions.Multiline | RegexOptions.Singleline | RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value : "";
    }

    private static int? Int(string section, string key)
    {
        var m = Regex.Match(section, "^\\s*" + key + "\\s*=\\s*(-?\\d+)", RegexOptions.Multiline | RegexOptions.IgnoreCase);
        return m.Success && int.TryParse(m.Groups[1].Value, out var v) ? v : null;
    }
}
