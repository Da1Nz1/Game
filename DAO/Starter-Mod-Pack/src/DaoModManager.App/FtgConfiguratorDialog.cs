using DaoModManager.Core.Auxiliary;
using DaoModManager.Core.Util;

namespace DaoModManager.App;

/// <summary>
/// 打开 FtG 配置器。打开前自动备份它会改写的设置文件夹，并提供一键还原。
/// 配置器只会在玩家点「打开配置器」后运行；不是整合包自带的版本时，还要玩家确认来源。
/// </summary>
public sealed class FtgConfiguratorDialog : Form
{
    private readonly AppHost _host;
    private readonly TextBox _path = new();
    private readonly Label _status = new();
    private readonly Label _result = new();
    private readonly CheckBox _confirmed = new();
    private string? _hash;
    private Button? _open;
    private readonly Label _currentSizes = new();
    private readonly ComboBox _versions = new();
    private FlowLayoutPanel? _restoreRow;
    private IReadOnlyList<FtgSettingsVersion> _available = [];

    public FtgConfiguratorDialog(AppHost host)
    {
        _host = host;
        Text = "调整游戏字号";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(760, 480);
        BackColor = Theme.Canvas;
        Font = Theme.Body;
        // 先挂起布局，等控件全部建好再缩放；否则缩放会在窗口还是空的时候执行，后加的控件不会跟着放大。
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Build();
        Shown += async (_, _) =>
        {
            // 已保存的路径仍有效就不动；失效（例如换了整合包文件夹）时重新建议。
            if (HasConfigurator()) return;
            var candidate = BundledConfigurator()
                ?? await Task.Run(() => ToolPathSuggestions.Find(_host, "FtG_UIMod_Config.exe"));
            if (!IsDisposed && !HasConfigurator() && candidate is not null) _path.Text = candidate;
        };
        // 从配置器切回来时，设置可能已经变了；顺手留一份备份，每次改动都能退回。
        Activated += (_, _) => RefreshRestore();
        Ui.ApplyTo(this);
        ResumeLayout(false);
        PerformLayout();
    }

    private void Build()
    {
        var card = Theme.CardPanel();
        card.Dock = DockStyle.Fill;
        var title = Theme.SectionTitle("调整游戏字号");
        title.Dock = DockStyle.Top;
        var hint = Theme.WrapLabel("改对白和界面文字的大小。每次改动都会自动备份，可以选任意一份还原。", Theme.Small, Theme.Muted, 700);
        hint.Dock = DockStyle.Top;
        hint.Padding = new Padding(0, 2, 0, 8);

        var form = new TableLayoutPanel
        {
            Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3, RowCount = 1, Padding = new Padding(0, 4, 0, 4)
        };
        form.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        form.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var caption = Theme.Label("FtG 配置器", Theme.Font(9, FontStyle.Bold));
        caption.Anchor = AnchorStyles.Left;
        form.Controls.Add(caption, 0, 0);
        Theme.StyleText(_path);
        _path.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        _path.Margin = new Padding(8, 4, 6, 4);
        _path.Text = _host.Settings.FtgConfiguratorPath ?? "";
        _path.TextChanged += (_, _) => RefreshTool();
        form.Controls.Add(_path, 1, 0);
        form.Controls.Add(Theme.SecondaryButton("选择", (_, _) => PickFile()), 2, 0);

        _status.Dock = DockStyle.Top;
        _status.AutoSize = true;
        _status.Font = Theme.Body;
        _status.Padding = new Padding(0, 2, 0, 6);
        Theme.StyleCheckBox(_confirmed);
        _confirmed.Text = "我确认这个配置器来自可信来源";
        _confirmed.Dock = DockStyle.Top;
        _confirmed.CheckedChanged += (_, _) => RefreshOpen();

        var guide = Theme.WrapLabel(Ui.Language == UiLanguage.English
            ? "How to adjust\n" +
              "1. Close the game, then click Open configurator. The first tab, Cutscenes, holds the dialogue sizes.\n" +
              "2. Subtitles size = NPC subtitles; Responses size = player options.\n" +
              "3. The author suggests about 16. Increase it a little at a time; very large sizes may overlap."
            : "怎么调\n" +
              "1. 先退出游戏，再点「打开配置器」。第一页 Cutscenes 就是对白字号。\n" +
              "2. Subtitles size 是 NPC 字幕，Responses size 是玩家选项。\n" +
              "3. 作者建议 16 左右；嫌小就每次加一点，太大可能会重叠。",
            Theme.Body, Theme.Ink, 700);
        guide.Dock = DockStyle.Top;
        guide.Padding = new Padding(0, 10, 0, 0);
        _currentSizes.Dock = DockStyle.Top;
        _currentSizes.AutoSize = true;
        _currentSizes.Font = Theme.Font(9.3f, FontStyle.Bold);
        _currentSizes.Padding = new Padding(0, 10, 0, 0);
        _restoreRow = new FlowLayoutPanel
        {
            Dock = DockStyle.Top, AutoSize = true, WrapContents = false, Padding = new Padding(0, 6, 0, 0), Visible = false
        };
        var restoreLabel = Theme.Label("还原到：", Theme.Body);
        restoreLabel.Margin = new Padding(0, 8, 6, 0);
        Theme.StyleCombo(_versions);
        _versions.DropDownStyle = ComboBoxStyle.DropDownList;
        _versions.Width = 430;
        _versions.Margin = new Padding(0, 5, 8, 0);
        _restoreRow.Controls.Add(restoreLabel);
        _restoreRow.Controls.Add(_versions);
        _restoreRow.Controls.Add(Theme.SecondaryButton("还原这一份", (_, _) => RestoreSettings()));
        _result.Dock = DockStyle.Top;
        _result.AutoSize = true;
        _result.Font = Theme.Font(9.3f, FontStyle.Bold);
        _result.ForeColor = Theme.Success;
        _result.Padding = new Padding(0, 10, 0, 0);

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft
        };
        _open = Theme.PrimaryButton("打开配置器", (_, _) => OpenConfigurator());
        buttons.Controls.Add(_open);
        buttons.Controls.Add(Theme.SecondaryButton("关闭", (_, _) => DialogResult = DialogResult.Cancel));
        card.Controls.Add(buttons);
        card.Controls.Add(_result);
        card.Controls.Add(_restoreRow);
        card.Controls.Add(_currentSizes);
        card.Controls.Add(guide);
        card.Controls.Add(_confirmed);
        card.Controls.Add(_status);
        card.Controls.Add(form);
        card.Controls.Add(hint);
        card.Controls.Add(title);
        Controls.Add(card);
        card.SizeChanged += (_, _) => _status.MaximumSize = _result.MaximumSize = _currentSizes.MaximumSize =
            new Size(Math.Max(1, card.ClientSize.Width - card.Padding.Horizontal), 0);
        RefreshTool();
        RefreshRestore();
    }

    private void PickFile()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "选择 FtG UI 配置器",
            Filter = "可执行文件 (*.exe)|*.exe",
            CheckFileExists = true
        };
        if (BundledConfigurator() is { } bundled)
            dialog.InitialDirectory = Path.GetDirectoryName(bundled);
        if (dialog.ShowDialog(this) == DialogResult.OK) _path.Text = dialog.FileName;
    }

    private string ConfiguratorPath => _path.Text.Trim().Trim('"');

    private bool HasConfigurator() => File.Exists(ConfiguratorPath);

    private bool IsBundledVersion => string.Equals(_hash, FtgConfiguratorService.BundledSha256,
        StringComparison.OrdinalIgnoreCase);

    private string? BundledConfigurator() =>
        ToolPathSuggestions.FindBundled(_host, "FtG_UI_Config", "FtG_UIMod_Config.exe");

    private FtgConfigBackup? Backup() => _host.Profile is { } profile
        ? new FtgConfigBackup(profile.UserRoot, _host.DataRoot) : null;

    private void RefreshTool()
    {
        _hash = HasConfigurator() ? Hashing.Sha256File(ConfiguratorPath) : null;
        var known = IsBundledVersion;
        _status.Text = Ui.T(_hash is null ? "没有找到配置器。请点「选择」，位置在整合包的 extras\\FtG_UI_Config 里。" : known ? "✓ 已找到整合包自带的配置器，可以直接打开。" : "这不是整合包自带的那个配置器，请先确认来源再打开。");
        _status.ForeColor = known ? Theme.Success : Theme.Warn;
        _confirmed.Checked = _hash is not null && !known &&
            string.Equals(_hash, _host.Settings.FtgConfiguratorSha256, StringComparison.OrdinalIgnoreCase);
        _confirmed.Visible = _hash is not null && !known;
        RefreshOpen();
    }

    private void RefreshOpen()
    {
        if (_open is not null) _open.Enabled = _hash is not null && (IsBundledVersion || _confirmed.Checked);
    }

    private void RefreshRestore()
    {
        if (_restoreRow is null) return;
        try
        {
            var backup = Backup();
            backup?.Backup();
            _available = backup?.Versions() ?? [];
            var sizes = backup?.CurrentSizes;
            var tooBig = sizes is not null && Math.Max(sizes.Subtitles, sizes.Responses) > 20;
            _currentSizes.Text = sizes is null ? "" : Ui.T("现在：") + Describe(sizes) +
                (tooBig ? "\n" + Ui.T("字号偏大：长句里的中文可能只剩黑边，建议先改成 16。") : "");
            _currentSizes.ForeColor = tooBig ? Theme.Warn : Theme.Ink;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _available = [];
        }
        // 列表没变就不重填，免得切换窗口时丢掉玩家刚选的那一项。
        var items = _available.Select(DescribeVersion).ToArray();
        if (!items.SequenceEqual(_versions.Items.Cast<string>()))
        {
            _versions.Items.Clear();
            _versions.Items.AddRange(items.Cast<object>().ToArray());
            if (items.Length > 0) _versions.SelectedIndex = 0;
        }
        // 没有可还原的内容时直接不显示，避免灰按钮让人以为能点。
        _restoreRow.Visible = items.Length > 0;
    }

    private static string Describe(FtgSizes s) =>
        Ui.F("字幕 {0} · 选项 {1}", s.Subtitles, s.Responses) + " · " + Ui.T(s.SubtitlesAtBottom ? "字幕在下方" : "字幕在上方");

    private static string DescribeVersion(FtgSettingsVersion v)
    {
        if (v.Absent) return Ui.T("模组默认（还没改过字号时）");
        var time = v.SavedUtc.ToLocalTime();
        var day = time.Date == DateTime.Today ? Ui.T("今天") : time.ToString("yyyy-MM-dd");
        return day + " " + time.ToString("HH:mm:ss") + " · " + (v.Sizes is null ? Ui.T("字号未知") : Describe(v.Sizes));
    }

    private void OpenConfigurator()
    {
        var backup = Backup();
        if (backup is null)
        {
            Theme.ShowError(this, "请先在首页确认游戏目录。");
            return;
        }
        try { backup.Backup(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Theme.ShowError(this, Ui.T("没能备份现在的设置，所以没有打开配置器：") + ex.Message);
            return;
        }
        var result = new FtgConfiguratorService().Open(new FtgConfiguratorOptions
        {
            ConfiguratorPath = ConfiguratorPath,
            ExpectedSha256 = _hash,
            UserRoot = _host.Profile?.UserRoot,
            PlayerConfirmedTool = IsBundledVersion || _confirmed.Checked,
            ConfigAndDllBackedUp = true
        });
        if (!result.Success)
        {
            Theme.ShowError(this, result.Message ?? "配置器未打开。");
            return;
        }
        _host.Settings.FtgConfiguratorPath = ConfiguratorPath;
        _host.Settings.FtgConfiguratorSha256 = result.ActualSha256;
        _host.SaveSettings();
        _result.Text = Ui.T("配置器已打开，原来的设置已备份。改完关闭它，再进游戏看效果。");
        RefreshRestore();
    }

    private void RestoreSettings()
    {
        if (_versions.SelectedIndex < 0 || _versions.SelectedIndex >= _available.Count) return;
        var version = _available[_versions.SelectedIndex];
        if (MessageBox.Show(this, Ui.T("还原到这一份设置吗？请先关闭配置器和游戏。现在的设置会另存，之后还能换回来。") + "\n\n" + DescribeVersion(version),
                Ui.T("还原字号设置"), MessageBoxButtons.YesNo,
                MessageBoxIcon.Question) != DialogResult.Yes) return;
        try
        {
            if (Backup() is not { } backup) return;
            backup.Restore(version);
            _result.Text = Ui.T("已还原。重新启动游戏后生效。");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Theme.ShowError(this, ex.Message);
        }
        RefreshRestore();
    }
}
