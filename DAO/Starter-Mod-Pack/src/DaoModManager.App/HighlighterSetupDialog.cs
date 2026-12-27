using DaoModManager.Core.Util;

namespace DaoModManager.App;

/// <summary>
/// Settings for a player-supplied auto-highlight / auto-advance helper.  The
/// manager never downloads it, never runs a copy from a mod pack, and only starts
/// the exact file whose SHA-256 the player confirmed.
/// </summary>
public sealed class HighlighterSetupDialog : Form
{
    private readonly AppHost _host;
    private readonly TextBox _path = new();
    private readonly Label _hash = new();
    private readonly CheckBox _confirm = new();
    private readonly CheckBox _sideButton = new();
    private readonly CheckBox _enabled = new();

    public HighlighterSetupDialog(AppHost host)
    {
        _host = host;
        Text = "自动高亮／自动前进设置";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(680, 470);
        BackColor = Theme.Canvas;
        Font = Theme.Body;
        // 先挂起布局，等控件全部建好再缩放；否则缩放会在窗口还是空的时候执行，后加的控件不会跟着放大。
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Build();
        Shown += async (_, _) =>
        {
            if (!string.IsNullOrEmpty(_path.Text)) return;
            // 整合包附带了这个工具时优先建议包里那份（仍需玩家核对并勾选确认，管理器不会自动运行）。
            var bundled = _host.PackRoot is null ? null : Path.Combine(_host.PackRoot, "extras",
                "自动高亮与自动前进", "automove_stickyhighlights_mouse4.exe");
            var candidate = bundled is not null && File.Exists(bundled) ? bundled
                : await Task.Run(() => ToolPathSuggestions.Find(_host, "automove_stickyhighlights_mouse4.exe"));
            if (!IsDisposed && string.IsNullOrEmpty(_path.Text) && candidate is not null) _path.Text = candidate;
        };
        Ui.ApplyTo(this);
        ResumeLayout(false);
        PerformLayout();
    }

    private void Build()
    {
        var card = Theme.CardPanel();
        card.Dock = DockStyle.Fill;
        var title = Theme.SectionTitle("设置自动高亮／自动前进");
        title.Dock = DockStyle.Top;
        var hint = Theme.WrapLabel(
            "请选择作者提供的辅助程序。管理器只保存路径与 SHA-256，并在你确认后随游戏启动；" +
            "不会从分享包自动解压或运行任何程序。",
            Theme.Small, Theme.Muted, 620);
        hint.Dock = DockStyle.Top;
        hint.Padding = new Padding(0, 2, 0, 8);

        var form = new TableLayoutPanel
        {
            Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3, RowCount = 0,
            Padding = new Padding(0, 4, 0, 4)
        };
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        form.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        form.Controls.Add(Theme.Label("辅助程序 EXE", Theme.Font(9, FontStyle.Bold)), 0, 0);
        Theme.StyleText(_path);
        _path.Dock = DockStyle.Fill;
        _path.Margin = new Padding(0, 4, 6, 4);
        _path.Text = _host.Settings.HighlighterPath ?? "";
        _path.TextChanged += (_, _) =>
        {
            RefreshHash();
            _confirm.Checked = false;
            _sideButton.Checked = false;
        };
        form.Controls.Add(_path, 1, 0);
        form.Controls.Add(Theme.SecondaryButton("选择…", (_, _) => PickFile()), 2, 0);

        form.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        form.Controls.Add(Theme.Label("SHA-256", Theme.Font(9, FontStyle.Bold)), 0, 1);
        _hash.AutoSize = true;
        _hash.Font = Theme.Mono;
        _hash.ForeColor = Theme.Muted;
        form.Controls.Add(_hash, 1, 1);
        form.SetColumnSpan(_hash, 2);

        form.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Theme.StyleCheckBox(_confirm);
        _confirm.Text = "我确认该辅助程序的来源，并核对上述 SHA-256";
        _confirm.Checked = !string.IsNullOrWhiteSpace(_host.Settings.HighlighterSha256);
        form.Controls.Add(_confirm, 1, 2);
        form.SetColumnSpan(_confirm, 2);

        form.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Theme.StyleCheckBox(_sideButton);
        _sideButton.Text = "我确认这是鼠标侧键版（或作者标注的兼容版本）";
        _sideButton.Checked = _host.Settings.HighlighterSideButtonConfirmed;
        form.Controls.Add(_sideButton, 1, 3);
        form.SetColumnSpan(_sideButton, 2);

        form.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Theme.StyleCheckBox(_enabled);
        _enabled.Text = "默认在“启动游戏”时先启动它，再通过 Steam 启动游戏";
        _enabled.Checked = _host.Settings.HighlighterEnabled;
        form.Controls.Add(_enabled, 1, 4);
        form.SetColumnSpan(_enabled, 2);

        var note = Theme.WrapLabel(
            "如果来源、版本或哈希无法确认，请不要启用。助手写入的按键/自动前进设置不受本管理器事务管理；" +
            "在游戏内验证前不会标记为“已实测”。",
            Theme.Small, Theme.Warn, 620);
        note.Dock = DockStyle.Top;
        note.Padding = new Padding(0, 8, 0, 0);

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft };
        var save = Theme.PrimaryButton("保存", (_, _) => Save());
        var cancel = Theme.SecondaryButton("取消", (_, _) => DialogResult = DialogResult.Cancel);
        buttons.Controls.Add(save);
        buttons.Controls.Add(cancel);

        card.Controls.Add(buttons);
        card.Controls.Add(note);
        card.Controls.Add(form);
        card.Controls.Add(hint);
        card.Controls.Add(title);
        Controls.Add(card);
        card.SizeChanged += (_, _) => hint.MaximumSize = note.MaximumSize =
            new Size(Math.Max(1, card.ClientSize.Width - card.Padding.Horizontal), 0);
        RefreshHash();
        _confirm.Checked = Hashing.IsHexSha256(_host.Settings.HighlighterSha256) &&
            string.Equals(_hash.Text, _host.Settings.HighlighterSha256, StringComparison.OrdinalIgnoreCase);
    }

    private void PickFile()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "选择自动高亮／自动前进辅助程序",
            Filter = "可执行文件 (*.exe)|*.exe",
            CheckFileExists = true
        };
        if (dialog.ShowDialog(this) == DialogResult.OK)
        {
            _path.Text = dialog.FileName;
            _confirm.Checked = false;
            _sideButton.Checked = false;
        }
    }

    private void RefreshHash()
    {
        Theme.SetHashText(_hash,
            File.Exists(_path.Text) ? Hashing.Sha256File(_path.Text) : Ui.T("未选择辅助程序"));
    }

    private void Save()
    {
        try
        {
            var path = _path.Text.Trim().Trim('"');
            if (string.IsNullOrWhiteSpace(path))
            {
                _host.Settings.HighlighterPath = null;
                _host.Settings.HighlighterSha256 = null;
                _host.Settings.HighlighterEnabled = false;
                _host.Settings.HighlighterSideButtonConfirmed = false;
                _host.SaveSettings();
                DialogResult = DialogResult.OK;
                return;
            }
            if (!File.Exists(path))
                throw new InvalidOperationException("辅助程序路径不存在。");
            if (!_confirm.Checked)
                throw new InvalidOperationException("请先确认辅助程序来源与 SHA-256。");
            var actual = Hashing.Sha256File(path);
            if (!string.Equals(actual, _hash.Text, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("辅助程序自核对后已改变，请重新选择并确认。");
            if (_enabled.Checked && !_sideButton.Checked)
                throw new InvalidOperationException("请确认这是鼠标侧键版（或作者标注的兼容版本），或先不要启用。");
            _host.Settings.HighlighterPath = path;
            _host.Settings.HighlighterSha256 = actual;
            _host.Settings.HighlighterEnabled = _enabled.Checked;
            _host.Settings.HighlighterSideButtonConfirmed = _sideButton.Checked;
            _host.SaveSettings();
            DialogResult = DialogResult.OK;
        }
        catch (Exception ex)
        {
            Theme.ShowError(this, ex.Message, "未保存");
        }
    }
}
