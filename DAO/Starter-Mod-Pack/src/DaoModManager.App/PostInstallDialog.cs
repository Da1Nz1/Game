using System.Diagnostics;
using DaoModManager.Core.Auxiliary;

namespace DaoModManager.App;

/// <summary>Post-install completion page with the game-text and helper entries.</summary>
public sealed class PostInstallDialog : Form
{
    private readonly IShell _shell;
    private readonly string _summary;
    private readonly bool _hasFtg;
    private readonly bool _hasDafix;
    public bool Navigated { get; private set; }

    public PostInstallDialog(IShell shell, string summary)
    {
        _shell = shell;
        _summary = summary;
        var mods = shell.Host.Inventory?.Mods ?? [];
        _hasFtg = mods.Any(m => m.AddInKeys.Any(k =>
            k.Uid.Equals("FTG_UIMOD", StringComparison.OrdinalIgnoreCase)));
        var dafix = shell.Host.Inventory?.Dafix;
        _hasDafix = dafix is not null &&
                    (dafix.AsiPresent || dafix.DinputPresent || dafix.IniPresent || dafix.HistoricalLoaded);
        Text = "安装完成";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ClientSize = new Size(760, 540);
        BackColor = Theme.Canvas;
        Font = Theme.Body;
        // 先挂起布局，等控件全部建好再缩放；否则缩放会在窗口还是空的时候执行，后加的控件不会跟着放大。
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Build();
        Ui.ApplyTo(this);
        ResumeLayout(false);
        PerformLayout();
    }

    private void Build()
    {
        var card = Theme.CardPanel();
        card.Dock = DockStyle.Top;
        card.AutoSize = true;
        var title = Theme.Label("安装完成", Theme.Font(17, FontStyle.Bold));
        title.Dock = DockStyle.Top;
        var body = Theme.WrapLabel(_summary, Theme.Body, Theme.Ink, 700);
        body.Dock = DockStyle.Top;
        body.Padding = new Padding(0, 8, 0, 8);
        var hint = Theme.WrapLabel(
            "安装前的文件已经备份，想撤销时到「历史与设置」。",
            Theme.Small, Theme.Muted, 700);
        hint.Dock = DockStyle.Top;

        var entries = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true,
            Padding = new Padding(0, 2, 0, 8)
        };
        if (_hasFtg)
        {
            var ftg = Theme.SecondaryButton("调整游戏字号…",
                (_, _) => new FtgConfiguratorDialog(_shell.Host).ShowDialog(this));
            entries.Controls.Add(ftg);
        }
        var highlighter = Theme.SecondaryButton("设置自动高亮／自动前进",
            (_, _) => new HighlighterSetupDialog(_shell.Host).ShowDialog(this));
        entries.Controls.Add(highlighter);
        if (_hasDafix)
        {
            entries.Controls.Add(Theme.SecondaryButton("打开 DAFix.ini…", (_, _) => OpenDafixIni()));
        }
        if (_shell.Host.Profile is not null)
            entries.Controls.Add(Theme.SecondaryButton("游戏画面设置…", (_, _) =>
            {
                using var display = new DisplaySettingsDialog(_shell.Host);
                display.ShowDialog(this);
            }));
        entries.Controls.Add(Theme.GhostButton("打开历史与设置", (_, _) =>
        {
            Navigated = true;
            DialogResult = DialogResult.OK;
            _shell.NavigateTo("history");
        }));

        var usage = Theme.WrapLabel(BuildUsageTips(), Theme.Small, Theme.Muted, 700);
        usage.Dock = DockStyle.Top;
        usage.Padding = new Padding(0, 8, 0, 0);

        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(12, 4, 12, 10)
        };
        buttons.Controls.Add(Theme.PrimaryButton("完成", (_, _) => DialogResult = DialogResult.OK));
        buttons.Controls.Add(Theme.SecondaryButton("启动游戏", (_, _) => LaunchGame()));
        var othersTitle = Theme.Label("其他设置（可选）", Theme.H3);
        othersTitle.Dock = DockStyle.Top;
        othersTitle.Padding = new Padding(0, 10, 0, 2);
        card.Controls.Add(usage);
        card.Controls.Add(entries);
        card.Controls.Add(othersTitle);
        if (_shell.Host.Profile is not null) card.Controls.Add(BuildMemoryPatch());
        card.Controls.Add(hint);
        card.Controls.Add(body);
        card.Controls.Add(title);
        var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        scroll.Controls.Add(card);
        scroll.SizeChanged += (_, _) =>
        {
            var width = Math.Max(1, scroll.ClientSize.Width - card.Padding.Horizontal - SystemInformation.VerticalScrollBarWidth);
            foreach (var label in new[] { body, hint, usage }) label.MaximumSize = new Size(width, 0);
        };
        Controls.Add(scroll);
        Controls.Add(buttons);
    }

    /// <summary>4GB 补丁最影响稳定性，单独放在最前面；已开启时只显示状态。</summary>
    private Panel BuildMemoryPatch()
    {
        var box = new Panel
        {
            Dock = DockStyle.Top, AutoSize = true, BackColor = Theme.AccentSoft, Padding = new Padding(14, 10, 14, 10)
        };
        bool? enabled = null;
        try { enabled = _shell.Host.InspectLaa().Current.LargeAddressAware; }
        catch { /* 读不到状态时照常给出入口，由 4GB 窗口显示原因。 */ }
        if (enabled == true)
        {
            var done = Theme.Label("✓ 4GB 内存补丁已开启。", Theme.H3, Theme.Success);
            done.Dock = DockStyle.Top;
            box.BackColor = Theme.SuccessSoft;
            box.Controls.Add(done);
            return box;
        }
        var why = Theme.WrapLabel(
            "建议先做这一步：老游戏默认只能用 2GB 内存，装了模组后容易崩溃。原来的主程序会先备份，随时可以恢复。",
            Theme.Body, Theme.Ink, 660);
        why.Dock = DockStyle.Top;
        why.Padding = new Padding(0, 0, 0, 8);
        var row = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true };
        row.Controls.Add(Theme.PrimaryButton("开启 4GB 内存补丁（强烈建议）…", (_, _) =>
        {
            using var laa = new LaaAdvancedDialog(_shell);
            if (laa.ShowDialog(this) != DialogResult.OK) return;
            Navigated = true;
            DialogResult = DialogResult.OK;
        }));
        box.Controls.Add(row);
        box.Controls.Add(why);
        return box;
    }

    private string BuildUsageTips()
    {
        var mods = _shell.Host.Inventory?.Mods ?? [];
        var has = (string uid) => mods.Any(m => m.AddInKeys.Any(k =>
            k.Uid.Equals(uid, StringComparison.OrdinalIgnoreCase)));
        var tips = new List<string>();
        if (has("WRK_RESPEC_MOD") && !has("denl_healingfix"))
            tips.Add(Ui.T("旧档提示缺洗点模组时，先取消读档。若原档用过独立受治疗加成修复，请在整合包中补选，再用副本读档。"));
        if (has("WRK_RESPEC_MOD")) tips.Add(Ui.T("洗点乌鸦：进游戏后按作者说明在营地/角色处使用；只影响当前存档。"));
        if (has("bf_magic_locks")) tips.Add(Ui.T("开锁魔法：对锁施放；以“适用战役”里启用的条目为准。"));
        if (has("Mer_Storage")) tips.Add(Ui.T("营地储物箱：进入营地后使用新增储物箱。"));
        if (mods.Any(m => m.DisplayName.Contains("tactic", StringComparison.OrdinalIgnoreCase)))
            tips.Add(Ui.T("战术槽：在战术界面查看新增槽位；兼容性以作者说明为准。"));
        return tips.Count == 0
            ? Ui.T("进游戏怎么用：先看模组详情里的原作者说明；本管理器不替作者猜测游戏内入口。")
            : Ui.T("进游戏怎么用：") + "\n" + string.Join("\n", tips);
    }

    private void OpenDafixIni()
    {
        var gameRoot = _shell.Host.Profile?.GameRoot;
        if (gameRoot is null) return;
        var path = Path.Combine(gameRoot, "bin_ship", "DAFix.ini");
        try
        {
            if (!File.Exists(path)) throw new FileNotFoundException(Ui.T("当前游戏目录里没有 DAFix.ini。"));
            Process.Start(new ProcessStartInfo("notepad.exe") { UseShellExecute = false, ArgumentList = { path } });
        }
        catch (Exception ex) { Theme.ShowError(this, ex.Message, Ui.T("无法打开 DAFix.ini")); }
    }

    private void LaunchGame()
    {
        var result = _shell.Host.LaunchGame(_shell.Host.Settings.HighlighterEnabled);
        MessageBox.Show(this, result.Message,
            result.Success ? "已请求启动" : "无法启动",
            MessageBoxButtons.OK, result.Success ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
    }
}
