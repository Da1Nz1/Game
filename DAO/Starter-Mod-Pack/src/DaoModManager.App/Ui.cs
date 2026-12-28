using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using DaoModManager.Core.Display;

namespace DaoModManager.App;

public enum UiLanguage
{
    Chinese,
    English
}

/// <summary>
/// Unified manager-UI string table.  The manager language is deliberately separate
/// from the game translation mode; only this table and the rebuild of the shell are
/// affected when the player switches language.
/// </summary>
public static class Ui
{
    private static readonly Dictionary<string, string> English =
        new(StringComparer.Ordinal);
    private static readonly List<(Regex Pattern, string Replacement)> EnglishPatterns =
    [
        (new Regex(@"^当前导入的整合包（(.+?)）不带天邈1\.05 (中英对照|精修中文)（霞鹜文楷）。.*$", RegexOptions.Compiled | RegexOptions.Singleline),
            "The imported pack ($1) does not include Tianmiao 1.05. Tianmiao 1.05 ships with pack 1.1 and later: on the Mod pack page click \"Choose pack folder…\" and pick the extracted 1.1 folder, or close the manager and start it with \"启动模组管理器.cmd\" inside the 1.1 folder."),
        (new Regex(@"^(\d+) 个模组文件，已选 (\d+) 项；安装前会先列出要改动的文件。$", RegexOptions.Compiled),
            "$1 source packages, $2 components selected; a file-level preview is shown before anything is installed."),
        (new Regex(@"^有 (\d+) 个官方 DLC / 赠品没有登记$", RegexOptions.Compiled),
            "$1 official DLC / bonus items are not registered"),
        (new Regex(@"^游戏画面已设为窗口模式 (\d+)×(\d+)。$", RegexOptions.Compiled),
            "Game display set to windowed $1×$2."),
        (new Regex(@"^已就绪 · (\d+) 个模组对象$", RegexOptions.Compiled),
            "Ready · $1 mod object(s)"),
        (new Regex(@"^游戏已就绪 · 已装 (\d+) 个模组$", RegexOptions.Compiled),
            "Game ready · $1 mod(s) installed"),
        (new Regex(@"^(.+)等 (\d+) 个$", RegexOptions.Compiled),
            "$1 and others ($2)"),
        (new Regex(@"^发现 (\d+) 次没有完成的安装（可能是中途关机或程序被关闭）。请先点「修复中断的安装」，之后才能撤销。$", RegexOptions.Compiled),
            "$1 interrupted install(s) found (e.g. power loss or the app was closed). Click “Repair interrupted install” before undoing."),
        (new Regex(@"^发现 (\d+) 次没有完成的安装（可能是中途关机或程序被关闭）。\n修复后游戏会回到安装前的状态，之后才能继续安装。现在修复吗？$", RegexOptions.Compiled),
            "$1 interrupted install(s) found (e.g. power loss or the app was closed).\nRepairing returns the game to its pre-install state; you can install again afterwards. Repair now?"),
        (new Regex(@"^发现 (\d+) 个上次未完成的事务。$", RegexOptions.Compiled),
            "$1 unfinished transaction(s) found."),
        (new Regex(@"^还缺 (\d+) 个原包；补齐前不会写入。$", RegexOptions.Compiled),
            "$1 source(s) still missing; nothing is written until they are provided."),
        (new Regex(@"^仍有 (\d+) 个阻塞项/冲突需要在预览页处理。$", RegexOptions.Compiled),
            "$1 blocker(s)/conflict(s) still need review on the preview page."),
        (new Regex(@"^计划包含 (\d+) 个文件变更，(\d+) 个 AddIn 文件变更；$", RegexOptions.Compiled),
            "Plan contains $1 file change(s) and $2 AddIn change(s);"),
        (new Regex(@"^安装完成：(\d+) 个文件。$", RegexOptions.Compiled),
            "Install complete: $1 file(s)."),
        (new Regex(@"^撤销完成：(\d+) 个文件。$", RegexOptions.Compiled),
            "Undo complete: $1 file(s)."),
        (new Regex(@"^已选 (\d+) 个组件$", RegexOptions.Compiled),
            "$1 component(s) selected"),
        (new Regex(@"^(\d+) 个文件$", RegexOptions.Compiled), "$1 file(s)")
    ];

    public static UiLanguage Language { get; private set; } = UiLanguage.Chinese;

    public static string CultureCode => Language == UiLanguage.English ? "en-US" : "zh-CN";

    static Ui()
    {
        try
        {
            var assembly = typeof(Ui).Assembly;
            using var stream = assembly.GetManifestResourceStream("DaoModManager.App.ui-strings.json");
            if (stream is null) return;
            using var doc = JsonDocument.Parse(stream);
            if (!doc.RootElement.TryGetProperty("en", out var en)) return;
            foreach (var property in en.EnumerateObject())
            {
                if (property.Value.ValueKind == JsonValueKind.String)
                    English[property.Name] = property.Value.GetString() ?? property.Name;
            }
        }
        catch
        {
            // Falling back to Chinese is safer than preventing the manager from starting.
        }
    }

    public static void Configure(string? culture)
    {
        Language = string.Equals(culture, "en-US", StringComparison.OrdinalIgnoreCase) ||
                   string.Equals(culture, "en", StringComparison.OrdinalIgnoreCase)
            ? UiLanguage.English
            : UiLanguage.Chinese;
    }

    public static string T(string chinese)
    {
        if (Language != UiLanguage.English) return chinese;
        if (English.TryGetValue(chinese, out var translated)) return translated;
        foreach (var (pattern, replacement) in EnglishPatterns)
        {
            if (pattern.IsMatch(chinese))
                return pattern.Replace(chinese, replacement);
        }
        return chinese;
    }

    public static string F(string chineseTemplate, params object?[] args)
    {
        // 先翻译模板再填数字；模板没有译文时再按整句（含正则模式）翻译。
        var translated = T(chineseTemplate);
        return !string.Equals(translated, chineseTemplate, StringComparison.Ordinal)
            ? string.Format(translated, args)
            : T(string.Format(chineseTemplate, args));
    }

    /// <summary>Display name for the current manager language.  This never feeds a plan.</summary>
    public static string ModName(DisplayNameResult? name, string fallback = "未知模组")
    {
        if (name is null) return T(fallback);
        if (name.IsAlias && !string.IsNullOrWhiteSpace(name.DisplayName)) return name.DisplayName;
        if (Language == UiLanguage.English)
        {
            if (!string.IsNullOrWhiteSpace(name.EnglishName)) return name.EnglishName;
            if (!string.IsNullOrWhiteSpace(name.OriginalName) &&
                !DisplayNameService.ContainsChinese(name.OriginalName)) return name.OriginalName;
            if (!string.IsNullOrWhiteSpace(name.OriginalName)) return name.OriginalName;
        }
        if (!string.IsNullOrWhiteSpace(name.DisplayName)) return name.DisplayName;
        if (!string.IsNullOrWhiteSpace(name.OriginalName)) return name.OriginalName;
        return T(fallback);
    }

    /// <summary>Translate a fixed UI sentence or a known dynamic sentence.</summary>
    /// <summary>计划说明有的以“：文件路径”结尾，只翻译前半句。</summary>
    public static string Note(string text)
    {
        var at = text.LastIndexOf('：');
        if (at < 0) return T(text);
        var head = T(text[..(at + 1)]);
        return head == text[..(at + 1)] ? T(text) : head + text[(at + 1)..];
    }

    public static string Translate(string text)
    {
        if (string.IsNullOrEmpty(text) || Language != UiLanguage.English) return text;
        var leading = text.Length - text.TrimStart().Length;
        var prefix = leading > 0 ? text[..leading] : "";
        var core = leading > 0 ? text[leading..] : text;
        return prefix + T(core);
    }

    /// <summary>
    /// Equivalent of applying a resource set to a built WinForms tree.  User data
    /// (mod names, paths, UIDs) is intentionally not touched; only UI text and
    /// headers are translated.
    /// </summary>
    public static void ApplyTo(Control root)
    {
        if (Language != UiLanguage.English) return;
        ApplyOne(root);
        foreach (Control child in root.Controls)
            ApplyTo(child);
    }

    private static void ApplyOne(Control control)
    {
        switch (control)
        {
            case Form form:
                form.Text = Translate(form.Text);
                break;
            case TextBox textBox:
                textBox.PlaceholderText = Translate(textBox.PlaceholderText);
                break;
            case ComboBox combo:
                for (var i = 0; i < combo.Items.Count; i++)
                {
                    if (combo.Items[i] is not string item) continue;
                    var translated = Translate(item);
                    if (translated != item) combo.Items[i] = translated;
                }
                break;
            case DataGridView grid:
                foreach (DataGridViewColumn column in grid.Columns)
                    column.HeaderText = Translate(column.HeaderText);
                break;
            case Label or Button or CheckBox or RadioButton or GroupBox or TabPage or LinkLabel:
                var text = control.Text;
                if (!string.IsNullOrEmpty(text))
                {
                    var translated = Translate(text);
                    if (!string.Equals(translated, text, StringComparison.Ordinal))
                        control.Text = translated;
                }
                break;
        }
        if (!string.IsNullOrEmpty(control.AccessibleName))
            control.AccessibleName = Translate(control.AccessibleName);
        if (control is TabControl tabs)
        {
            foreach (TabPage page in tabs.TabPages)
                page.Text = Translate(page.Text);
        }
    }
}
