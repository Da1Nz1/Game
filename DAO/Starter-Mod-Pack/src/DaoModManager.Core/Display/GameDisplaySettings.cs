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
            backup = Path.Combine(backupDir, $"DragonAge.ini.{DateTime.Now:yyyyMMdd-HHmmss-fff}-{Guid.NewGuid():N}.bak");
            File.Copy(path, backup, overwrite: false);
            (text, encoding) = ReadText(backup);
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
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        bool created = false;
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                created = true;
                stream.Write(encoding.GetPreamble());
                stream.Write(encoding.GetBytes(text));
                stream.Flush(true);
            }
            if (backup is not null && !File.ReadAllBytes(path).SequenceEqual(File.ReadAllBytes(backup)))
                throw new IOException("画面设置已由其他程序更改，请重新打开。");
            File.Move(temp, path, overwrite: backup is not null);
            created = false;
        }
        finally { if (created) File.Delete(temp); }
        return backup;
    }

    private static string SetValues(string text, (string Key, string Value)[] values)
    {
        var newline = Regex.Match(text, @"\r\n|\n|\r").Value;
        if (newline.Length == 0) newline = "\r\n";
        var lines = Regex.Split(text, @"(?<=\n)|(?<=\r)(?!\n)").ToList();
        var start = lines.FindIndex(l => l.Trim().Equals("[VideoOptions]", StringComparison.OrdinalIgnoreCase));
        if (start < 0)
        {
            if (text.Length > 0 && !text.EndsWith('\n') && !text.EndsWith('\r')) lines.Add(newline);
            start = lines.Count;
            lines.Add("[VideoOptions]" + newline);
        }
        var end = lines.FindIndex(start + 1, l => l.TrimStart().StartsWith('['));
        if (end < 0) end = lines.Count;
        foreach (var (key, value) in values)
        {
            var match = new Regex(@"^([ \t]*" + key + @"[ \t]*=[ \t]*)[^;\r\n# \t]*", RegexOptions.IgnoreCase);
            bool found = false;
            for (int i = start + 1; i < end; ++i)
            {
                if (!match.IsMatch(lines[i])) continue;
                lines[i] = match.Replace(lines[i], m => m.Groups[1].Value + value);
                found = true;
            }
            if (!found) lines.Insert(start + 1, key + "=" + value + newline);
            if (!found) end++;
        }
        if (!lines[start].EndsWith('\n') && !lines[start].EndsWith('\r')) lines[start] += newline;
        return string.Concat(lines);
    }

    private static (string Text, Encoding Encoding) ReadText(string path)
    {
        var bytes = File.ReadAllBytes(path);
        foreach (Encoding enc in new Encoding[] { new UTF32Encoding(false,true,true), new UTF32Encoding(true,true,true),
            new UnicodeEncoding(false,true,true), new UnicodeEncoding(true,true,true), new UTF8Encoding(true,true) })
        {
            var bom = enc.GetPreamble();
            if (bytes.AsSpan().StartsWith(bom)) return (enc.GetString(bytes, bom.Length, bytes.Length - bom.Length), enc);
        }
        // Byte-preserving view for BOM-less UTF-8 and legacy ANSI. Only ASCII keys/digits change.
        if (bytes.Contains((byte)0)) throw new InvalidDataException("无法安全识别画面设置编码。");
        return (Encoding.Latin1.GetString(bytes), Encoding.Latin1);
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
