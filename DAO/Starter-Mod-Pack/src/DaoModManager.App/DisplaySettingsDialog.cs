using DaoModManager.Core.Display;

namespace DaoModManager.App;

/// <summary>
/// 游戏画面设置：推荐“窗口模式 + 屏幕分辨率”（DAFix 会把它变成无边框），也允许玩家自己选。
/// 自动模式会在每次从管理器启动游戏前核对一次。只改 DragonAge.ini 的三项和一条 Windows 兼容设置，都能改回。
/// </summary>
public sealed class DisplaySettingsDialog : Form
{
    private readonly AppHost _host;
    private readonly RadioButton _auto = new();
    private readonly RadioButton _windowed = new();
    private readonly CheckBox _dpi = new();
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
        ClientSize = new Size(680, 500);
        BackColor = Theme.Canvas;
        Font = Theme.Body;
        // 先挂起布局，等控件全部建好再缩放；否则缩放会在窗口还是空的时候执行，后加的控件不会跟着放大。
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        // 可输入的下拉框会默认全选文字，看起来像选错了；打开后取消选中。
        Shown += (_, _) => BeginInvoke(() => _resolution.Select(0, 0));
        Build();
        Ui.ApplyTo(this);
        ResumeLayout(false);
        PerformLayout();
    }

    /// <summary>主屏幕的实际分辨率（按物理像素）。</summary>
    public static Size ScreenResolution()
    {
        var b = Screen.PrimaryScreen?.Bounds ?? new Rectangle(0, 0, 1920, 1080);
        return new Size(b.Width, b.Height);
    }

    /// <summary>Windows 显示缩放百分比（登录时的主屏幕）。</summary>
    public static int ScalePercent()
    {
        using var g = Graphics.FromHwnd(IntPtr.Zero);
        return (int)Math.Round(g.DpiX / 96f * 100);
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
            "推荐选「自动」：用窗口模式和屏幕分辨率，装了 DAFix 后没有边框，看起来和全屏一样。" +
            "以后从管理器启动游戏时会先检查一次，换了显示器也会自动改好。改完下次启动游戏生效。",
            Theme.Small, Theme.Muted, width));

        _current.AutoSize = true;
        _current.MaximumSize = new Size(width, 0);
        _current.Font = Theme.Font(9.3f, FontStyle.Bold);
        _current.Margin = new Padding(0, 10, 0, 6);
        flow.Controls.Add(_current);

        var target = ScreenResolution();
        _auto.Font = Theme.Font(9.3f, FontStyle.Bold); _auto.ForeColor = Theme.Ink;
        _auto.Text = Ui.F("自动匹配屏幕 {0}×{1}（推荐）", target.Width, target.Height);
        _auto.AutoSize = true;
        _windowed.Font = Theme.Body; _windowed.ForeColor = Theme.Ink;
        _windowed.Text = "手动：窗口模式";
        _windowed.AutoSize = true;
        _fullscreen.Font = Theme.Body; _fullscreen.ForeColor = Theme.Ink;
        _fullscreen.Text = "手动：全屏（游戏原来的方式；如果白屏卡住，请改回自动）";
        _fullscreen.AutoSize = true;
        flow.Controls.Add(_auto);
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
        Theme.StyleCheckBox(_dpi);
        _dpi.Text = "防止 Windows 缩放把画面放大到屏幕外（高 DPI）";
        _dpi.Margin = new Padding(3, 10, 0, 0);
        flow.Controls.Add(_dpi);
        flow.Controls.Add(Theme.WrapLabel("等同于在 DAOrigins.exe 属性里改高 DPI 设置，不改游戏文件。想改回：选“手动”，取消这个勾，再保存。", Theme.Small, Theme.Muted, width));
        _auto.CheckedChanged += (_, _) => RefreshMode();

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
        // 只有玩家明确选过手动，才保留和屏幕不同的分辨率；否则默认选屏幕分辨率。
        var manual = _host.Settings.AutoDisplay == false;
        var keepCurrent = manual && current is { Exists: true, LooksLikeFirstRunDefault: false } && current.Width > 800;
        _resolution.SelectedIndex = keepCurrent && options.Count > 1 && options[1].Contains('（') &&
                                    options[1].Contains(Ui.T("（现在的设置）")) ? 1 : 0;
        _dpi.Checked = !manual || DpiEnabled();
        if (!manual) _auto.Checked = true;
        else if (current is { Exists: true, FullScreen: true }) _fullscreen.Checked = true;
        else _windowed.Checked = true;
        RefreshMode();
    }

    private bool DpiEnabled()
    {
        try { return _host.Profile is not null && _host.DpiCompat().IsEnabled; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return false; }
    }

    private void RefreshMode()
    {
        _resolution.Enabled = _dpi.Enabled = !_auto.Checked;
        if (!_auto.Checked) return;
        if (_resolution.Items.Count > 0) _resolution.SelectedIndex = 0;
        _dpi.Checked = true;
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
        if (new Core.Util.WindowsGameProcessProbe().IsGameRunning())
        {
            Theme.ShowError(this, "游戏正在运行。请先退出游戏再保存，否则游戏退出时会把设置改回去。");
            return;
        }
        if (_auto.Checked)
        {
            SaveAuto();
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
            if (_dpi.Checked) _host.DpiCompat().Enable();
            else _host.DpiCompat().Disable();
            _host.Settings.AutoDisplay = false;
            _host.SaveSettings();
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

    private void SaveAuto()
    {
        try
        {
            var changed = _host.ApplyAutoDisplay();
            MessageBox.Show(this, Ui.T(changed ? "已自动匹配屏幕，下次启动游戏生效。" : "已经和屏幕一致，不需要改动。以后启动游戏前会自动检查。"),
                Ui.T("游戏画面设置"), MessageBoxButtons.OK, MessageBoxIcon.Information);
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex)
        {
            Theme.ShowError(this, Ui.T("保存失败：") + ex.Message);
        }
    }
}
