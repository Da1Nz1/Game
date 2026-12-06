using DaoModManager.Core.Display;

namespace DaoModManager.App;

/// <summary>
/// 游戏画面设置：推荐“窗口模式 + 屏幕分辨率”（DAFix 会把它变成无边框），也允许玩家自己选。
/// 只改 DragonAge.ini 的三项，修改前备份原文件。
/// </summary>
public sealed class DisplaySettingsDialog : Form
{
    private readonly AppHost _host;
    private readonly RadioButton _windowed = new();
    private readonly RadioButton _fullscreen = new();
    private readonly ComboBox _resolution = new();
    private readonly Label _current = new();

    public DisplaySettingsDialog(AppHost host)
    {
        _host = host;
        Text = "游戏画面设置";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(680, 440);
        BackColor = Theme.Canvas;
        Font = Theme.Body;
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Build();
        Ui.ApplyTo(this);
    }

    /// <summary>主屏幕的实际分辨率（按物理像素）。</summary>
    public static Size ScreenResolution()
    {
        var b = Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1920, 1080);
        return new Size(b.Width, b.Height);
    }

    private void Build()
    {
        var flow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
            Padding = new Padding(20, 16, 20, 8),
            BackColor = Theme.Card
        };
        var width = 620;
        flow.Controls.Add(Theme.SectionTitle("游戏画面设置"));
        flow.Controls.Add(Theme.WrapLabel(
            "游戏第一次启动会用「全屏 800×600」，在很多新电脑上会白屏卡住。推荐「窗口模式 + 屏幕分辨率」：" +
            "装了 DAFix 后窗口没有边框，看起来和全屏一样。改完下次启动游戏生效；之后也可以在游戏里的" +
            "「选项 → 图像」自己调整，或随时回到这里改。",
            Theme.Small, Theme.Muted, width));

        _current.AutoSize = true;
        _current.MaximumSize = new Size(width, 0);
        _current.Font = Theme.Font(9.3f, FontStyle.Bold);
        _current.Margin = new Padding(0, 10, 0, 6);
        flow.Controls.Add(_current);

        _windowed.Font = Theme.Body; _windowed.ForeColor = Theme.Ink;
        _windowed.Text = "推荐：窗口模式（配合 DAFix 为无边框全屏效果）";
        _windowed.AutoSize = true;
        _fullscreen.Font = Theme.Body; _fullscreen.ForeColor = Theme.Ink;
        _fullscreen.Text = "全屏（游戏原来的方式；如果白屏卡住，请改回推荐）";
        _fullscreen.AutoSize = true;
        flow.Controls.Add(_windowed);
        flow.Controls.Add(_fullscreen);

        var resRow = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, Margin = new Padding(0, 10, 0, 0) };
        var resLabel = Theme.Label("分辨率：", Theme.Font(9.3f, FontStyle.Bold));
        resLabel.Margin = new Padding(0, 6, 6, 0);
        resRow.Controls.Add(resLabel);
        Theme.StyleCombo(_resolution);
        _resolution.DropDownStyle = ComboBoxStyle.DropDown;
        _resolution.Width = 260;
        resRow.Controls.Add(_resolution);
        flow.Controls.Add(resRow);
        flow.Controls.Add(Theme.WrapLabel("可以直接输入，例如 1920×1080 或 1920x1080。", Theme.Small, Theme.Muted, width));

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom, Height = 58, FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(16, 10, 16, 10), BackColor = Theme.Canvas
        };
        buttons.Controls.Add(Theme.PrimaryButton("保存", (_, _) => Save()));
        buttons.Controls.Add(Theme.SecondaryButton("取消", (_, _) => { DialogResult = DialogResult.Cancel; Close(); }));
        Controls.Add(flow);
        Controls.Add(buttons);
        LoadValues();
    }

    private void LoadValues()
    {
        var user = _host.Profile?.UserRoot;
        var screen = ScreenResolution();
        var current = user is null ? null : GameDisplaySettings.Read(user);
        if (current is null || !current.Exists)
            _current.Text = Ui.T("当前：还没有游戏设置文件（游戏第一次启动后才会生成）。现在保存也可以，游戏会沿用。");
        else
            _current.Text = Ui.T("当前：") + (current.FullScreen == false ? Ui.T("窗口模式") : Ui.T("全屏")) +
                            $" · {current.Width?.ToString() ?? "?"}×{current.Height?.ToString() ?? "?"}" +
                            (current.LooksLikeFirstRunDefault ? Ui.T("（游戏首次启动的默认值，容易白屏卡住）") : "");
        var options = new List<string> { $"{screen.Width}×{screen.Height}" + Ui.T("（当前屏幕）") };
        if (current?.Width is int w && current.Height is int h && (w != screen.Width || h != screen.Height) && w > 800)
            options.Add($"{w}×{h}" + Ui.T("（现在的设置）"));
        foreach (var s in new[] { "3840×2160", "2560×1600", "2560×1440", "1920×1200", "1920×1080", "1600×900", "1366×768" })
            if (!options.Any(o => o.StartsWith(s, StringComparison.Ordinal))) options.Add(s);
        _resolution.Items.AddRange(options.Cast<object>().ToArray());
        var keepCurrent = current is { Exists: true, LooksLikeFirstRunDefault: false } && current.Width > 800;
        _resolution.SelectedIndex = keepCurrent && options.Count > 1 && options[1].Contains('（') &&
                                    options[1].Contains(Ui.T("（现在的设置）")) ? 1 : 0;
        if (current is { Exists: true, LooksLikeFirstRunDefault: false, FullScreen: true }) _fullscreen.Checked = true;
        else _windowed.Checked = true;
    }

    private static bool TryParse(string text, out int width, out int height)
    {
        width = height = 0;
        var m = System.Text.RegularExpressions.Regex.Match(text, @"(\d{3,5})\s*[×xX*]\s*(\d{3,5})");
        return m.Success && int.TryParse(m.Groups[1].Value, out width) && int.TryParse(m.Groups[2].Value, out height);
    }

    private void Save()
    {
        if (_host.Profile is null)
        {
            Theme.ShowError(this, "请先确认游戏与用户目录。");
            return;
        }
        if (!TryParse(_resolution.Text, out var w, out var h) || w < 640 || h < 480)
        {
            Theme.ShowError(this, "分辨率格式不对，请写成 1920×1080 这样的形式。");
            return;
        }
        try
        {
            var backup = GameDisplaySettings.Apply(_host.Profile.UserRoot, _host.DataRoot, _fullscreen.Checked, w, h);
            MessageBox.Show(this,
                Ui.T("已保存，下次启动游戏生效。") + (backup is null ? "" : "\n\n" + Ui.T("原设置已备份到：") + "\n" + backup),
                Ui.T("游戏画面设置"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex)
        {
            Theme.ShowError(this, Ui.T("保存失败：") + ex.Message + "\n\n" + Ui.T("如果游戏正在运行，请先退出游戏再试。"));
        }
    }
}
