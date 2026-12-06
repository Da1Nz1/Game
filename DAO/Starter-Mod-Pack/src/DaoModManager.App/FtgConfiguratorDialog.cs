using DaoModManager.Core.Auxiliary;
using DaoModManager.Core.Util;

namespace DaoModManager.App;

/// <summary>
/// Opens a player-selected FtG UI configurator.  The manager never launches a
/// program from a pack and does not edit FtG Config/DLLs itself; if the target
/// user root or tool version cannot be proven, it shows manual guidance instead.
/// </summary>
public sealed class FtgConfiguratorDialog : Form
{
    private readonly AppHost _host;
    private readonly TextBox _path = new();
    private readonly Label _hash = new();
    private readonly CheckBox _confirmed = new();
    private readonly CheckBox _backedUp = new();
    private readonly Label _manual = new();

    public FtgConfiguratorDialog(AppHost host)
    {
        _host = host;
        Text = "调整游戏字号 / Configure Game Text Size";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(820, 650);
        BackColor = Theme.Canvas;
        Font = Theme.Body;
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Build();
        Shown += async (_, _) =>
        {
            if (!string.IsNullOrEmpty(_path.Text)) return;
            var candidate = await Task.Run(() => ToolPathSuggestions.Find(_host, "FtG_UIMod_Config.exe"));
            if (!IsDisposed && string.IsNullOrEmpty(_path.Text) && candidate is not null) _path.Text = candidate;
        };
        Ui.ApplyTo(this);
    }

    private void Build()
    {
        var card = Theme.CardPanel();
        card.Dock = DockStyle.Fill;
        var title = Theme.SectionTitle("调整 FtG 游戏字号");
        title.Dock = DockStyle.Top;
        var hint = Theme.WrapLabel(
            "管理器只打开你明确选择的 FtG 配置器，不会从整合包解压或运行程序，也不会删除 Config 目录/DLL。" +
            "第三方配置器可能直接写入用户目录，写入不受本管理器事务保护；请先自行备份。",
            Theme.Small, Theme.Muted, 760);
        hint.Dock = DockStyle.Top;
        hint.Padding = new Padding(0, 2, 0, 8);

        var form = new TableLayoutPanel
        {
            Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3, RowCount = 0,
            Padding = new Padding(0, 4, 0, 4)
        };
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 106));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        form.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        form.Controls.Add(Theme.Label("FtG 配置器", Theme.Font(9, FontStyle.Bold)), 0, 0);
        Theme.StyleText(_path);
        _path.Dock = DockStyle.Fill;
        _path.Margin = new Padding(0, 4, 6, 4);
        _path.Text = _host.Settings.FtgConfiguratorPath ?? "";
        _path.TextChanged += (_, _) =>
        {
            RefreshHash();
            _confirmed.Checked = false;
            _backedUp.Checked = false;
        };
        form.Controls.Add(_path, 1, 0);
        var pick = Theme.SecondaryButton("选择", (_, _) => PickFile());
        pick.Margin = new Padding(4, 4, 0, 4);
        form.Controls.Add(pick, 2, 0);

        form.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        form.Controls.Add(Theme.Label("SHA-256", Theme.Font(9, FontStyle.Bold)), 0, 1);
        _hash.AutoSize = true;
        _hash.Font = Theme.Mono;
        _hash.ForeColor = Theme.Muted;
        form.Controls.Add(_hash, 1, 1);
        form.SetColumnSpan(_hash, 2);

        form.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Theme.StyleCheckBox(_confirmed);
        _confirmed.Text = "我确认这是 FtG 作者/官方配置器，并接受它可能写入当前用户目录";
        _confirmed.AutoSize = true;
        form.Controls.Add(_confirmed, 1, 2);
        form.SetColumnSpan(_confirmed, 2);

        form.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Theme.StyleCheckBox(_backedUp);
        _backedUp.Text = "我已备份 Config 目录与 DLL；配置器写入不经管理器事务回滚";
        _backedUp.AutoSize = true;
        form.Controls.Add(_backedUp, 1, 3);
        form.SetColumnSpan(_backedUp, 2);

        _manual.Dock = DockStyle.Top;
        _manual.Font = Theme.Small;
        _manual.ForeColor = Theme.Ink;
        _manual.AutoSize = true;
        _manual.MaximumSize = new Size(760, 0);
        _manual.Padding = new Padding(0, 8, 0, 0);
        var userRoot = ShortenPath(_host.Profile?.UserRoot ?? "（尚未确认）");
        _manual.Text = Ui.Language == UiLanguage.English
            ? "Manual guide (when the configurator cannot confirm the target user folder)\r\n" +
              "1. Select the current BioWare user folder in the configurator or FtG settings: " + userRoot + "\r\n" +
              "2. Recommended bilingual sizes: NPC subtitles 24, player options 20; scale by resolution per the configurator.\r\n" +
              "3. To compare first, keep the current size and change one item before checking in game.\r\n" +
              "4. If the configurator does not show the current user folder, stop writing, restore your backup and use only the author's manual steps.\r\n" +
              "5. The manager will not edit Config for you or run an EXE from a mod pack."
            : "手动指引（当配置器无法确认目标用户目录时）\r\n" +
              "1. 在配置器或 FtG 设置中选择当前 BioWare 用户目录：" + userRoot + "\r\n" +
              "2. 推荐双语字号：NPC 字幕 24，玩家选项 20；分辨率变化时按配置器说明缩放。\r\n" +
              "3. 想先比较效果时可保留现有字号，只调整一项后进游戏检查。\r\n" +
              "4. 如配置器不显示当前用户目录，请停止写入，恢复备份，并只使用作者说明中的手动步骤。\r\n" +
              "5. 管理器不会替你修改 Config，也不会执行整合包内的 EXE。";

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft };
        buttons.Controls.Add(Theme.PrimaryButton("打开配置器", (_, _) => OpenConfigurator()));
        buttons.Controls.Add(Theme.SecondaryButton("关闭", (_, _) => DialogResult = DialogResult.Cancel));
        card.Controls.Add(buttons);
        card.Controls.Add(_manual);
        card.Controls.Add(form);
        card.Controls.Add(hint);
        card.Controls.Add(title);
        Controls.Add(card);
        card.SizeChanged += (_, _) => hint.MaximumSize = _manual.MaximumSize =
            new Size(Math.Max(1, card.ClientSize.Width - card.Padding.Horizontal), 0);
        RefreshHash();
        _confirmed.Checked = !string.IsNullOrWhiteSpace(_host.Settings.FtgConfiguratorSha256) &&
            string.Equals(_hash.Text, _host.Settings.FtgConfiguratorSha256, StringComparison.OrdinalIgnoreCase);
    }

    private static string ShortenPath(string path) => path.Length <= 96
        ? path
        : path[..44] + "…" + path[^46..];

    private void PickFile()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "选择 FtG UI 配置器",
            Filter = "可执行文件 (*.exe)|*.exe",
            CheckFileExists = true
        };
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            _path.Text = dialog.FileName;
            _confirmed.Checked = false;
            _backedUp.Checked = false;
        }
    }

    private void RefreshHash()
    {
        _hash.Text = File.Exists(_path.Text) ? Hashing.Sha256File(_path.Text) : "未选择配置器";
    }

    private void OpenConfigurator()
    {
        var selected = _path.Text.Trim().Trim('"');
        var sameAsSaved = string.Equals(selected, _host.Settings.FtgConfiguratorPath,
            StringComparison.OrdinalIgnoreCase);
        var expected = sameAsSaved ? _host.Settings.FtgConfiguratorSha256 : _hash.Text;
        var result = new FtgConfiguratorService().Open(new FtgConfiguratorOptions
        {
            ConfiguratorPath = selected,
            ExpectedSha256 = expected,
            UserRoot = _host.Profile?.UserRoot,
            PlayerConfirmedTool = _confirmed.Checked,
            ConfigAndDllBackedUp = _backedUp.Checked
        });
        if (!result.Success)
        {
            Theme.ShowError(this, result.Message ?? "配置器未打开。", "仅提供配置器或手动指引");
            return;
        }
        _host.Settings.FtgConfiguratorPath = selected;
        _host.Settings.FtgConfiguratorSha256 = result.ActualSha256;
        _host.SaveSettings();
        MessageBox.Show(this, result.Message, "配置器已打开", MessageBoxButtons.OK,
            MessageBoxIcon.Information);
        DialogResult = DialogResult.OK;
    }
}
