using System.Diagnostics;
using DaoModManager.Core.Models;
using DaoModManager.Core.Util;

namespace DaoModManager.App;

public sealed class HistorySettingsPage : UserControl, IPage
{
    private readonly IShell _shell;
    private readonly TabControl _tabs = new();
    private readonly DataGridView _transactions = Theme.Grid();
    private readonly Label _transactionHint = new();
    private readonly TextBox _steamPath = new();
    private readonly TextBox _gamePath = new();
    private readonly TextBox _userPath = new();
    private readonly TextBox _archivePath = new();
    private readonly TextBox _downloadPath = new();
    private readonly TextBox _highlighterPath = new();
    private readonly TextBox _pythonPath = new();
    private readonly Label _highlighterHash = new();
    private readonly CheckBox _highlighterConfirm = new();
    private readonly CheckBox _highlighterEnabled = new();
    private readonly CheckBox _highlighterSideButton = new();
    private readonly Label _systemStatus = new();
    private readonly ComboBox _uiLanguage = new();
    private bool _settingsLoaded;
    private bool _changingLanguage;

    public HistorySettingsPage(IShell shell)
    {
        _shell = shell;
        BackColor = Theme.Canvas;
        Build();
    }

    public int GetSelectedTabIndex() => _tabs.SelectedIndex;

    public void SetSelectedTabIndex(int index)
    {
        if (index >= 0 && index < _tabs.TabPages.Count)
            _tabs.SelectedIndex = index;
    }

    private void Build()
    {
        _tabs.Dock = DockStyle.Fill;
        _tabs.Font = Theme.Body;
        var txTab = new TabPage("安装记录与撤销") { BackColor = Theme.Canvas, Padding = new Padding(14) };
        var settingsTab = new TabPage("设置") { BackColor = Theme.Canvas, Padding = new Padding(14), AutoScroll = true };
        var diagTab = new TabPage("诊断与限制") { BackColor = Theme.Canvas, Padding = new Padding(14), AutoScroll = true };
        BuildTransactions(txTab);
        BuildSettings(settingsTab);
        BuildDiagnostics(diagTab);
        _tabs.TabPages.AddRange([txTab, settingsTab, diagTab]);
        Controls.Add(_tabs);
        _tabs.SelectedIndexChanged += (_, _) => RefreshView();
    }

    private void BuildTransactions(Control parent)
    {
        var card = Theme.CardPanel();
        card.Dock = DockStyle.Fill;
        var title = Theme.SectionTitle("安装记录与撤销");
        title.Dock = DockStyle.Top;
        _transactionHint.Dock = DockStyle.Top;
        _transactionHint.Font = Theme.Small;
        _transactionHint.ForeColor = Theme.Muted;
        _transactionHint.AutoSize = true;
        _transactionHint.Padding = new Padding(0, 4, 0, 8);
        _transactionHint.Text = "每次安装或切换语言都会留下一条记录和备份。选中一条点「撤销所选…」就能恢复到之前的样子，撤销前也会先给你看预览。";
        var bar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top, AutoSize = true, WrapContents = true,
            Padding = new Padding(0, 2, 0, 4)
        };
        bar.Controls.Add(Theme.PrimaryButton("刷新列表", (_, _) => RefreshView()));
        bar.Controls.Add(Theme.SecondaryButton("修复中断的安装", async (_, _) => await RecoverAsync()));
        bar.Controls.Add(Theme.SecondaryButton("重试恢复所选…", async (_, _) => await RetryRecoveryAsync()));
        bar.Controls.Add(Theme.SecondaryButton("撤销所选…", async (_, _) => await UndoAsync()));
        bar.Controls.Add(Theme.GhostButton("打开数据目录", (_, _) => OpenPath(_shell.Host.DataRoot)));
        ConfigureGrid();
        card.Controls.Add(_transactions);
        card.Controls.Add(bar);
        card.Controls.Add(_transactionHint);
        card.Controls.Add(title);
        parent.Controls.Add(card);
    }

    private void ConfigureGrid()
    {
        _transactions.Dock = DockStyle.Fill;
        _transactions.AutoGenerateColumns = false;
        _transactions.Columns.Clear();
        _transactions.Columns.Add(new DataGridViewTextBoxColumn { Name = "Time", HeaderText = "时间（本地）", FillWeight = 18 });
        _transactions.Columns.Add(new DataGridViewTextBoxColumn { Name = "Title", HeaderText = "内容", FillWeight = 26 });
        _transactions.Columns.Add(new DataGridViewTextBoxColumn { Name = "Phase", HeaderText = "状态", FillWeight = 10 });
        _transactions.Columns.Add(new DataGridViewTextBoxColumn { Name = "Commit", HeaderText = "已完成", FillWeight = 9 });
        _transactions.Columns.Add(new DataGridViewTextBoxColumn { Name = "Ops", HeaderText = "文件数", FillWeight = 8 });
        _transactions.Columns.Add(new DataGridViewTextBoxColumn { Name = "Id", HeaderText = "记录编号", FillWeight = 21 });
        _transactions.Columns.Add(new DataGridViewTextBoxColumn { Name = "Error", HeaderText = "错误 / 说明", FillWeight = 30 });
        Theme.FitColumns(_transactions);
    }

    private void BuildSettings(Control parent)
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, RowCount = 0,
            Padding = new Padding(0, 0, 8, 18)
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var pathCard = Theme.CardPanel();
        pathCard.AutoSize = true;
        pathCard.Dock = DockStyle.Top;
        var title = Theme.SectionTitle("路径与工具");
        title.Dock = DockStyle.Top;
        var hint = Theme.WrapLabel("设置仅保存在本机。路径可以是其他盘符、含中文/空格，以及系统重定向到 OneDrive 的 Documents。",
            Theme.Small, Theme.Muted, 900);
        hint.Dock = DockStyle.Top;
        hint.Padding = new Padding(0, 2, 0, 8);
        var form = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3, RowCount = 0 };
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 116));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 96));
        var row = 0;
        AddPathRow(form, row++, "steam.exe", _steamPath, () => BrowseFile(_steamPath, "steam.exe|steam.exe"));
        AddPathRow(form, row++, "游戏目录", _gamePath, () => BrowseFolder(_gamePath));
        AddPathRow(form, row++, "用户数据目录", _userPath, () => BrowseFolder(_userPath));
        AddPathRow(form, row++, "7-Zip (7z.exe)", _archivePath, () => BrowseFile(_archivePath, "7z.exe|7z.exe"));
        AddPathRow(form, row++, "下载目录", _downloadPath, () => BrowseFolder(_downloadPath));
        AddPathRow(form, row++, "Python", _pythonPath, () => BrowseFile(_pythonPath, "python.exe|python.exe"));
        AddPathRow(form, row++, "辅助程序 EXE", _highlighterPath, () =>
        {
            BrowseFile(_highlighterPath, "可执行文件 (*.exe)|*.exe");
            RefreshHighlighterHash();
        });
        _highlighterPath.TextChanged += (_, _) =>
        {
            if (_settingsLoaded) RefreshHighlighterHash();
        };
        _highlighterHash.Dock = DockStyle.Fill;
        _highlighterHash.ForeColor = Theme.Muted;
        Theme.SetHashText(_highlighterHash, Ui.T("未选择辅助程序"));
        form.Controls.Add(Theme.Label("辅助程序 SHA", Theme.Font(9, FontStyle.Bold)), 0, row);
        form.Controls.Add(_highlighterHash, 1, row++);
        Theme.StyleCheckBox(_highlighterConfirm);
        _highlighterConfirm.Text = "我确认该辅助程序的来源与上述 SHA-256";
        form.Controls.Add(_highlighterConfirm, 1, row++);
        Theme.StyleCheckBox(_highlighterSideButton);
        _highlighterSideButton.Text = "我确认这是鼠标侧键版（或作者标注的兼容版本）";
        form.Controls.Add(_highlighterSideButton, 1, row++);
        Theme.StyleCheckBox(_highlighterEnabled);
        _highlighterEnabled.Text = "默认在“启动游戏”时先启动该辅助程序（仍需要哈希匹配）";
        form.Controls.Add(_highlighterEnabled, 1, row++);
        var highlighterSetup = Theme.GhostButton("打开完整的高亮／自动前进设置…",
            (_, _) => new HighlighterSetupDialog(_shell.Host).ShowDialog(this));
        form.Controls.Add(highlighterSetup, 1, row++);
        var save = Theme.PrimaryButton("保存设置", async (_, _) => await SaveSettingsAsync());
        var openData = Theme.SecondaryButton("打开本机数据目录", (_, _) => OpenPath(_shell.Host.DataRoot));
        var language = Theme.GhostButton("语言与高级选项…", (_, _) => _shell.NavigateTo("sharelang"));
        var buttonRow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = false };
        buttonRow.Controls.Add(save);
        buttonRow.Controls.Add(openData);
        buttonRow.Controls.Add(language);
        pathCard.Controls.Add(buttonRow);
        pathCard.Controls.Add(form);
        pathCard.Controls.Add(hint);
        pathCard.Controls.Add(title);

        var statusCard = Theme.CardPanel();
        statusCard.Dock = DockStyle.Top;
        statusCard.Height = 170;
        var statusTitle = Theme.SectionTitle("只读诊断");
        statusTitle.Dock = DockStyle.Top;
        _systemStatus.Dock = DockStyle.Fill;
        _systemStatus.Font = Theme.Body;
        _systemStatus.ForeColor = Theme.Muted;
        _systemStatus.Padding = new Padding(0, 8, 0, 8);
        statusCard.Controls.Add(_systemStatus);
        statusCard.Controls.Add(statusTitle);

        var languageCard = BuildUiLanguageCard();
        root.Controls.Add(languageCard);
        root.Controls.Add(pathCard);
        root.Controls.Add(statusCard);
        parent.Controls.Add(root);
    }

    private Control BuildUiLanguageCard()
    {
        var card = Theme.CardPanel();
        card.AutoSize = true;
        card.Dock = DockStyle.Top;
        var title = Theme.SectionTitle("界面语言");
        title.Dock = DockStyle.Top;
        var hint = Theme.WrapLabel(
            "只切换管理器界面，不会改变游戏汉化、混合字体、组件选择或当前预览计划。重启后保留。",
            Theme.Small, Theme.Muted, 900);
        hint.Dock = DockStyle.Top;
        hint.Padding = new Padding(0, 2, 0, 8);
        var row = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = false };
        _uiLanguage.DropDownStyle = ComboBoxStyle.DropDownList;
        _uiLanguage.Width = 180;
        _uiLanguage.Font = Theme.Body;
        _uiLanguage.Items.AddRange(["简体中文", "English"]);
        _uiLanguage.SelectedIndex = Ui.Language == UiLanguage.English ? 1 : 0;
        _uiLanguage.SelectedIndexChanged += (_, _) =>
        {
            if (_changingLanguage) return;
            _changingLanguage = true;
            try
            {
                _shell.SwitchUiLanguage(_uiLanguage.SelectedIndex == 1
                    ? UiLanguage.English
                    : UiLanguage.Chinese);
            }
            finally { _changingLanguage = false; }
        };
        row.Controls.Add(_uiLanguage);
        card.Controls.Add(row);
        card.Controls.Add(hint);
        card.Controls.Add(title);
        return card;
    }

    private static void AddPathRow(TableLayoutPanel form, int row, string label, TextBox box, Action browse)
    {
        form.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // 按内容撑高，高缩放下按钮文字不再被挤掉
        form.Controls.Add(Theme.Label(label, Theme.Font(9, FontStyle.Bold)), 0, row);
        Theme.StyleText(box);
        box.Dock = DockStyle.Fill;
        box.Margin = new Padding(0, 4, 6, 4);
        form.Controls.Add(box, 1, row);
        var pick = Theme.SecondaryButton("选择…", (_, _) => browse());
        pick.Padding = new Padding(8, 0, 8, 0); // 默认内边距在高缩放下会把字挤掉
        form.Controls.Add(pick, 2, row);
    }

    private void BuildDiagnostics(Control parent)
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, RowCount = 0,
            Padding = new Padding(0, 0, 8, 18)
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        var card = Theme.CardPanel();
        card.AutoSize = true;
        card.Dock = DockStyle.Top;
        var title = Theme.SectionTitle("诊断导出与已知限制");
        title.Dock = DockStyle.Top;
        var hint = Theme.Label(
            "诊断默认替换游戏/用户路径、Windows 用户名、存档名；不包含存档内容、Steam 账号或游戏资源。" +
            "导出前可预览。建议在反馈问题时附上事务 ID 与诊断 JSON。",
            Theme.Small, Theme.Muted, false, 920);
        hint.Height = 35;
        hint.Dock = DockStyle.Top;
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true };
        buttons.Controls.Add(Theme.PrimaryButton("导出脱敏诊断…", (_, _) => ExportDiagnostics()));
        buttons.Controls.Add(Theme.SecondaryButton("打开 Last 事务目录", (_, _) =>
        {
            var tx = _shell.Host.Transactions().FirstOrDefault();
            if (tx is null) { _shell.Toast("没有事务。"); return; }
            OpenPath(Path.Combine(AppPaths.TransactionsRoot(_shell.Host.DataRoot), tx.TransactionId));
        }));
        var limitations = new TextBox
        {
            Dock = DockStyle.Top,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            Height = 380,
            Font = Theme.Body,
            BackColor = Theme.Card,
            BorderStyle = BorderStyle.None,
            Text = """
首版范围与已知限制

· 唯一目标：Windows 10/11 x64、Steam 终极版（App ID 47810），本篇与《觉醒》。GOG/EA App、Linux/Proton 不在首版范围。
· 常规安装不修改主程序。4GB 高级入口单独核对版本并要求确认。
· 普通包中的 EXE/DLL/ASI/BAT/PS1 等一律不执行、不部署；只有显式确认的 DAFix 专用配方可写 GAME/bin_ship，且默认阻止不同 loader。
· DAFix 安装必须单独确认；已存在的 DAFix.asi/dinput8.dll/ini 若内容不同会先阻塞，替换会进入事务与备份。
· 7z/RAR 通过随包或用户选定的 7-Zip 适配器处理；版本在总览中显示。ZIP/DAZIP 使用 .NET 标准库。
· 普通 ERF 比较外层文件名/哈希，《觉醒》无友伤扩展单独核验本机脚本，不解析内部资源；GDA/TLK/NCS 只做诊断与显式选择，不做内容级合并。
· 不同目录同名异内容若无法证明 Steam 终极版实际读取顺序，界面明确显示“未知”，不会把拖拽排序说成修改游戏规则。
· 天邈旧安装器首版只检测与手动引导，不执行不透明 EXE；未知归属的 TLK/GFX 默认保护。天邈＋混合字体为独立实验，不作为首版兼容承诺。
· 3DM 双语与混合字体必须在有权的本机资产上验证。附件测试只证明编排、路径和失败保护；游戏菜单、字幕、回答、《觉醒》和各 DLC 仍需实机。
· 混合字体生成器必须由玩家选定并确认固定版本；首版不自动下载、不执行清单中的任意命令。只有完整输入时才生成，失败保留当前语言。
· 分享包只使用相对目标和 SHA-256；未经许可的原包只引用不内置。存档、官方 DLC、Steam 账号和游戏资源不会进入分享包。
· 大型包采用流式哈希/复制；1.5 GB 基准可在开发机运行，耗时依磁盘性能变化。
· 首次启动若尚未产生 BioWare 用户目录，请先启动一次游戏，或手动确认有效根；扫描阶段不创建目录。
"""
        };
        card.Controls.Add(limitations);
        card.Controls.Add(buttons);
        card.Controls.Add(hint);
        card.Controls.Add(title);
        root.Controls.Add(card);
        parent.Controls.Add(root);
    }

    public void RefreshView()
    {
        var host = _shell.Host;
        if (!_settingsLoaded)
        {
            _steamPath.Text = host.Settings.SteamExePath ?? "";
            _gamePath.Text = host.Profile?.GameRoot ?? host.Settings.GameRoot ?? "";
            _userPath.Text = host.Profile?.UserRoot ?? host.Settings.UserRoot ?? "";
            _archivePath.Text = host.ArchiveTool;
            _downloadPath.Text = host.Settings.DownloadDirectory ?? "";
            _highlighterPath.Text = host.Settings.HighlighterPath ?? "";
            _pythonPath.Text = host.Settings.PythonPath ?? "";
            _highlighterEnabled.Checked = host.Settings.HighlighterEnabled;
            _highlighterConfirm.Checked = !string.IsNullOrWhiteSpace(host.Settings.HighlighterSha256);
            _highlighterSideButton.Checked = host.Settings.HighlighterSideButtonConfirmed;
            RefreshHighlighterHash();
            _settingsLoaded = true;
        }
        RefreshTransactions();
        UpdateSystemStatus();
        Ui.ApplyTo(this);
    }

    private void RefreshTransactions()
    {
        var txs = _shell.Host.Transactions();
        _transactions.Rows.Clear();
        foreach (var tx in txs)
        {
            var index = _transactions.Rows.Add(
                tx.CreatedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss"),
                tx.Plan?.Title ?? tx.PlanId,
                tx.Phase.ToString(),
                tx.CommitMarker ? Ui.T("是") : Ui.T("否"),
                tx.Plan?.FileOps.Count ?? 0,
                tx.TransactionId,
                tx.ErrorCode ?? tx.RecoveryMessage ?? "");
            _transactions.Rows[index].Tag = tx;
            if (tx.Phase == TransactionPhase.RecoveryRequired)
                _transactions.Rows[index].DefaultCellStyle.ForeColor = Theme.Danger;
            else if (!tx.CommitMarker)
                _transactions.Rows[index].DefaultCellStyle.ForeColor = Theme.Warn;
            else if (tx.MetadataFinalized)
                _transactions.Rows[index].DefaultCellStyle.BackColor = Theme.SuccessSoft;
        }
        var pending = _shell.Host.PendingTransactionCount();
        _transactionHint.Text = pending > 0
            ? $"发现 {pending} 次没有完成的安装（可能是中途关机或程序被关闭）。请先点「修复中断的安装」，之后才能撤销。"
            : "每次安装或切换语言都会留下一条记录和备份。选中一条点「撤销所选…」就能恢复到之前的样子，撤销前也会先给你看预览。";
        var backupBytes = txs.SelectMany(tx => tx.Backups).Where(b => b.Existed).Sum(b => b.Length);
        if (pending == 0)
            _transactionHint.Text = Ui.F("当前档案的备份记录合计 {0:N1} MiB。请从最近一笔开始预览撤销，勿手动删除备份。", backupBytes / 1048576d);
        _transactionHint.ForeColor = pending > 0 ? Theme.Danger : Theme.Muted;
    }

    private void UpdateSystemStatus()
    {
        var host = _shell.Host;
        var inv = host.Inventory;
        _systemStatus.Text = inv is null
            ? "尚未扫描。\n7-Zip：" + host.SevenZipVersion + "\n数据目录：" + host.DataRoot
            : $"GAME：{inv.Profile.GameRoot}\nUSER：{inv.Profile.UserRoot}\n" +
              $"LAA：{inv.Laf.Status} · DAFix：{inv.Dafix.Status} ({inv.Dafix.VersionFromLog ?? "版本未知"})\n" +
              $"7-Zip：{host.SevenZipVersion} · 7z.exe：{host.ArchiveTool}\n" +
              $"数据目录：{host.DataRoot}\n" +
              $"扫描时间：{inv.ScannedUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss} · " +
              $"AddIn 条目 {inv.AddIns.Count} · 资源 {inv.Files.Count}";
    }

    private async Task UndoAsync()
    {
        if (_transactions.SelectedRows.Count == 0)
        {
            _shell.Toast("请选择事务。", true);
            return;
        }
        if (_transactions.SelectedRows[0].Tag is not TransactionRecord tx) return;
        if (!tx.CommitMarker)
        {
            Theme.ShowError(this, "该事务未提交，不能撤销；请使用恢复。", "不能撤销");
            return;
        }
        try
        {
            var preview = _shell.Host.PreviewUndo(tx.TransactionId);
            if (!preview.CanUndo)
            {
                Theme.ShowError(this,
                    "撤销预览被阻塞，未改动任何文件：\n\n" +
                    string.Join("\n", preview.Blockers.Select(b => $"[{b.Code}] {b.Message} {b.RelativePath}")),
                    "撤销预览");
                return;
            }
            if (MessageBox.Show(this,
                    $"将撤销事务：\n{tx.Plan?.Title}\n{tx.TransactionId}\n\n" +
                    "撤销会再次备份当前文件，可恢复撤销本身。确认？",
                    "确认撤销", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;
            ApplyResult? result = null;
            await _shell.RunBusyAsync("正在撤销事务…", async (progress, ct) =>
            {
                result = await _shell.Host.UndoAsync(tx.TransactionId, progress, ct);
            }, canCancel: false);
            if (result is null) return;
            MessageBox.Show(this, result.Message, result.Success ? "撤销完成" : "撤销未完成",
                MessageBoxButtons.OK, result.Success ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
            RefreshView();
        }
        catch (Exception ex)
        {
            Theme.ShowError(this, ex.Message, "撤销失败");
        }
    }

    private async Task RetryRecoveryAsync()
    {
        if (_transactions.SelectedRows.Count == 0 ||
            _transactions.SelectedRows[0].Tag is not TransactionRecord tx)
        {
            _shell.Toast("请选择 RECOVERY_REQUIRED 事务。", true);
            return;
        }
        if (tx.Phase != TransactionPhase.RecoveryRequired)
        {
            Theme.ShowError(this, "所选事务不是 RECOVERY_REQUIRED；未改动。", "不能重试");
            return;
        }
        var files = tx.Plan?.FileOps
            .Where(o => File.Exists(Path.Combine(o.Root == RootKind.User
                ? tx.UserRoot ?? "" : tx.GameRoot ?? "",
                o.RelativePath.Replace('/', Path.DirectorySeparatorChar))))
            .Select(o => o.RelativePath).Take(12).ToList() ?? [];
        if (MessageBox.Show(this,
                "重试前请确认已在外部处理第三方文件；管理器仍会逐个核对哈希，不会覆盖第三个版本。\n\n" +
                "涉及文件：\n" + string.Join("\n", files) + "\n\n继续重试恢复吗？",
                "重试恢复", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
            return;
        try
        {
            RecoveryResult? result = null;
            await _shell.RunBusyAsync("正在重试恢复…", async (_, _) =>
                result = await _shell.Host.RetryRecoveryAsync(tx.TransactionId), canCancel: false);
            MessageBox.Show(this, result?.ErrorCode + "：" + string.Join("；", result?.Messages ?? []),
                result?.Success == true ? "恢复完成" : "仍需处理", MessageBoxButtons.OK,
                result?.Success == true ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
            RefreshView();
        }
        catch (Exception ex)
        {
            Theme.ShowError(this, ex.Message, "重试恢复失败");
        }
    }

    private async Task RecoverAsync()
    {
        if (_shell.Host.PendingTransactionCount() == 0)
        {
            _shell.Toast("没有未完成事务。");
            return;
        }
        try
        {
            RecoveryResult? result = null;
            await _shell.RunBusyAsync("正在收敛未完成事务…", async (_, _) =>
            {
                result = await _shell.Host.RecoverAsync();
            }, canCancel: false);
            if (result is null) return;
            MessageBox.Show(this,
                (result.Success ? "恢复完成。\n\n" : "恢复需要人工处理。\n\n") +
                string.Join("\n", result.Messages),
                "恢复结果", MessageBoxButtons.OK,
                result.Success ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
            RefreshView();
        }
        catch (Exception ex)
        {
            Theme.ShowError(this, ex.Message, "恢复失败");
        }
    }

    private async Task SaveSettingsAsync()
    {
        try
        {
            var host = _shell.Host;
            host.Settings.SteamExePath = NullIfEmpty(_steamPath.Text);
            host.Settings.DownloadDirectory = NullIfEmpty(_downloadPath.Text);
            var archive = _archivePath.Text.Trim().Trim('"');
            if (!string.IsNullOrWhiteSpace(archive) && !File.Exists(archive))
                throw new InvalidOperationException("7-Zip 路径不存在。");
            host.Settings.ArchiveToolPath = NullIfEmpty(archive);
            host.Settings.PythonPath = NullIfEmpty(_pythonPath.Text);
            if (_highlighterEnabled.Checked && !_highlighterConfirm.Checked)
                throw new InvalidOperationException("启用辅助程序前必须确认其 SHA-256。");
            if (_highlighterEnabled.Checked && !_highlighterSideButton.Checked)
                throw new InvalidOperationException("启用前请确认这是鼠标侧键版（或作者标注的兼容版本）。");
            if (!string.IsNullOrWhiteSpace(_highlighterPath.Text))
            {
                if (!File.Exists(_highlighterPath.Text))
                    throw new InvalidOperationException("辅助程序路径不存在。");
                host.Settings.HighlighterSha256 = Hashing.Sha256File(_highlighterPath.Text);
                host.Settings.HighlighterPath = _highlighterPath.Text.Trim();
            }
            else
            {
                host.Settings.HighlighterPath = null;
                host.Settings.HighlighterSha256 = null;
            }
            host.Settings.HighlighterEnabled = _highlighterEnabled.Checked;
            host.Settings.HighlighterSideButtonConfirmed = _highlighterSideButton.Checked;
            var game = _gamePath.Text.Trim().Trim('"');
            var user = _userPath.Text.Trim().Trim('"');
            await _shell.RunBusyAsync("正在保存设置并只读重新扫描…", async (progress, ct) =>
            {
                if (Directory.Exists(game) && Directory.Exists(user))
                {
                    host.SetProfile(game, user);
                    if (host.Profile is not null)
                        await host.ScanAsync(progress, ct);
                }
                host.SaveSettings();
            }, canCancel: false);
            _settingsLoaded = false;
            RefreshView();
            _shell.Toast("设置已保存。");
        }
        catch (Exception ex)
        {
            Theme.ShowError(this, ex.Message, "设置未保存");
        }
    }

    private void RefreshHighlighterHash()
    {
        if (File.Exists(_highlighterPath.Text))
        {
            Theme.SetHashText(_highlighterHash, Hashing.Sha256File(_highlighterPath.Text));
            _highlighterConfirm.Checked = false;
        }
        else Theme.SetHashText(_highlighterHash, Ui.T("未选择辅助程序"));
    }

    private void ExportDiagnostics()
    {
        if (_shell.Host.Profile is null)
        {
            Theme.ShowError(this, "路径未确认，无法导出诊断。");
            return;
        }
        string preview;
        try { preview = _shell.Host.DiagnosticPreview(); }
        catch (Exception ex) { Theme.ShowError(this,ex.Message); return; }
        if (!Review.Show(this,Ui.T("核对诊断内容后再保存"),preview,true)) return;
        using var dialog = new SaveFileDialog
        {
            Title = "保存脱敏诊断",
            Filter = "JSON (*.json)|*.json",
            FileName = $"dao-mm-diagnostics-{DateTime.Now:yyyyMMdd-HHmmss}.json"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            FileSystemUtil.AtomicWriteText(dialog.FileName,preview);
            MessageBox.Show(this, "诊断已导出（默认脱敏）：\n" + dialog.FileName,
                "导出完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            Theme.ShowError(this, ex.Message, "导出失败");
        }
    }

    private static string? NullIfEmpty(string value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim().Trim('"');

    private void BrowseFile(TextBox target, string filter)
    {
        using var dialog = new OpenFileDialog { Filter = filter, CheckFileExists = true };
        if (dialog.ShowDialog(this) == DialogResult.OK) target.Text = dialog.FileName;
    }

    private void BrowseFolder(TextBox target)
    {
        using var dialog = new FolderBrowserDialog { UseDescriptionForTitle = true };
        if (dialog.ShowDialog(this) == DialogResult.OK) target.Text = dialog.SelectedPath;
    }

    private void OpenPath(string path)
    {
        try
        {
            if (Directory.Exists(path) || File.Exists(path))
                Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
        }
        catch (Exception ex)
        {
            Theme.ShowError(this, ex.Message);
        }
    }
}
