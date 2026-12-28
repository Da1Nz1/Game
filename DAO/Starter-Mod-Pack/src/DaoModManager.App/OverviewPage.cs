using System.Diagnostics;
using System.Text;
using DaoModManager.Core.Display;
using DaoModManager.Core.Models;
using DaoModManager.Core.Sharing;
using DaoModManager.Core.Util;

namespace DaoModManager.App;

public sealed class OverviewPage : UserControl, IPage
{
    private readonly IShell _shell;
    private readonly Label _statePill = new();
    private readonly Label _heroTitle = new();
    private readonly Label _heroText = new();
    private readonly Button _primary = Theme.PrimaryButton("继续");
    private readonly Button _secondary = Theme.SecondaryButton("查看详细信息");
    private readonly Button _tertiary = Theme.GhostButton("设置");
    private Action? _primaryAction;
    private Action? _secondaryAction;
    private Action? _tertiaryAction;

    private readonly Label _gameState = new();
    private readonly Label _gameSub = new();
    private readonly Label _languageState = new();
    private readonly Label _languageSub = new();
    private readonly Label _pendingState = new();
    private readonly Label _pendingSub = new();
    private readonly Label _modsState = new();
    private readonly Label _modsSub = new();

    private readonly Panel _warning = new();
    private readonly Label _warningTitle = new();
    private readonly Label _warningText = new();
    private bool _hasWarning;
    private readonly Button _warningAction = Theme.SecondaryButton("处理");

    private readonly Panel _officialCard = new();
    private readonly FlowLayoutPanel _officialList = new();
    private readonly Button _detailsLink = Theme.GhostButton("详细信息");
    private bool _officialExpanded;

    private readonly Panel _details = new();
    private readonly ComboBox _gameCombo = new();
    private readonly ComboBox _userCombo = new();
    private readonly Label _gameEvidence = new();
    private readonly Label _userEvidence = new();
    private readonly Label _rawMetrics = new();
    private readonly Label _laaVerification = new();
    private string? _siblingPackRoot;

    public OverviewPage(IShell shell)
    {
        _shell = shell;
        BackColor = Theme.Canvas;
        AutoScroll = true;
        Build();
    }

    private void Build()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 1,
            RowCount = 0,
            Padding = new Padding(0, 0, 8, 12)
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowCount = 5;
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 116));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        var hero = Theme.CardPanel();
        hero.Dock = DockStyle.Top;
        hero.AutoSize = true;
        hero.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        var heroLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2,
            RowCount = 4,
            GrowStyle = TableLayoutPanelGrowStyle.FixedSize,
            Margin = Padding.Empty
        };
        heroLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        heroLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        for (var row = 0; row < heroLayout.RowCount; row++)
            heroLayout.RowStyles.Add(new RowStyle(SizeType.AutoSize));

        _statePill.AutoSize = true;
        _statePill.Font = Theme.Font(8.5f, FontStyle.Bold);
        _statePill.Padding = new Padding(9, 4, 9, 4);
        _statePill.BackColor = Theme.AccentSoft;
        _statePill.ForeColor = Theme.AccentDark;
        _statePill.Anchor = AnchorStyles.Left;
        _statePill.Margin = Padding.Empty;
        _heroTitle.AutoSize = true;
        _heroTitle.Dock = DockStyle.Top;
        _heroTitle.Font = Theme.H1;
        _heroTitle.ForeColor = Theme.Ink;
        _heroTitle.Margin = new Padding(3, 5, 3, 2);
        _heroText.AutoSize = true;
        _heroText.Dock = DockStyle.Top;
        _heroText.Font = Theme.Body;
        _heroText.ForeColor = Theme.Muted;
        _heroText.Margin = new Padding(3, 0, 3, 0);
        _primary.Click += (_, _) => _primaryAction?.Invoke();
        _secondary.Click += (_, _) => _secondaryAction?.Invoke();
        _tertiary.Click += (_, _) => _tertiaryAction?.Invoke();
        var actionRow = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            FlowDirection = FlowDirection.LeftToRight,
            Margin = new Padding(0, 19, 0, 0)
        };
        actionRow.Controls.AddRange([_primary, _secondary, _tertiary]);
        _detailsLink.Anchor = AnchorStyles.Right;
        _detailsLink.Margin = Padding.Empty;
        _detailsLink.Click += (_, _) => ToggleDetails();
        heroLayout.Controls.Add(_statePill, 0, 0);
        heroLayout.Controls.Add(_detailsLink, 1, 0);
        heroLayout.Controls.Add(_heroTitle, 0, 1);
        heroLayout.Controls.Add(_heroText, 0, 2);
        heroLayout.Controls.Add(actionRow, 0, 3);
        heroLayout.SetColumnSpan(_heroTitle, 2);
        heroLayout.SetColumnSpan(_heroText, 2);
        heroLayout.SetColumnSpan(actionRow, 2);
        hero.Controls.Add(heroLayout);
        hero.SizeChanged += (_, _) =>
        {
            var width = Math.Max(1, hero.DisplayRectangle.Width);
            heroLayout.MaximumSize = new Size(width, 0);
            _heroTitle.MaximumSize = new Size(Math.Max(1, width - _heroTitle.Margin.Horizontal), 0);
            _heroText.MaximumSize = new Size(Math.Max(1, width - _heroText.Margin.Horizontal), 0);
            actionRow.MaximumSize = new Size(width, 0);
        };

        var stats = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 104,
            ColumnCount = 4,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 12)
        };
        for (var i = 0; i < 4; i++) stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        stats.Controls.Add(Tile("游戏", _gameState, _gameSub), 0, 0);
        stats.Controls.Add(Tile("当前语言", _languageState, _languageSub), 1, 0);
        stats.Controls.Add(Tile("待处理", _pendingState, _pendingSub), 2, 0);
        stats.Controls.Add(Tile("模组", _modsState, _modsSub), 3, 0);
        var tiles = stats.Controls.Cast<Control>().ToArray();
        var adjusting = false;
        void FitTiles()
        {
            if (adjusting || stats.Width < 1) return;
            adjusting = true;
            stats.SuspendLayout();
            try
            {
                var line = Math.Max(16, _gameSub.Font.Height);
                var cols = stats.Width >= 50 * line ? 4 : stats.Width >= 23 * line ? 2 : 1;
                int rows=4/cols;
                var cellHeight=Math.Max(104,Math.Max(_gameSub.Bottom,_languageSub.Bottom)+line);
                if (stats.ColumnCount!=cols || stats.RowCount!=rows || stats.RowStyles.Count==0)
                {
                    stats.Controls.Clear();
                    stats.ColumnStyles.Clear();
                    stats.RowStyles.Clear();
                    stats.ColumnCount=cols;
                    stats.RowCount=rows;
                    for(int i=0;i<cols;i++) stats.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100f/cols));
                    for(int i=0;i<rows;i++) stats.RowStyles.Add(new RowStyle(SizeType.Percent,100f/rows));
                    for(int i=0;i<tiles.Length;i++) stats.Controls.Add(tiles[i],i%cols,i/cols);
                }
                var height=rows*(cellHeight+6);
                if (stats.Height!=height) stats.Height=height;
                if (root.RowStyles[2].Height!=height+stats.Margin.Vertical)
                    root.RowStyles[2].Height=height+stats.Margin.Vertical;
            }
            finally { stats.ResumeLayout(true); adjusting=false; }
        }
        stats.SizeChanged += (_,_)=>FitTiles();
        stats.HandleCreated += (_,_)=>FitTiles();
        _gameSub.FontChanged += (_,_)=>FitTiles();

        _warning.Dock = DockStyle.Top;
        _warning.Height = 112;
        _warning.Margin = new Padding(0, 0, 0, 12);
        _warning.BackColor = Theme.WarnSoft;
        _hasWarning = false;
        _warning.Visible = false;
        _warning.Paint += (_, e) =>
        {
            using var pen = new Pen(Color.FromArgb(230, 202, 145));
            e.Graphics.DrawRectangle(pen, 0, 0, _warning.Width - 1, _warning.Height - 1);
        };
        _warningTitle.Font = Theme.Font(9.8f, FontStyle.Bold);
        _warningTitle.ForeColor = Theme.Warn;
        _warningTitle.AutoSize = true;
        _warningTitle.Location = new Point(18, 14);
        _warningText.Font = Theme.Small;
        _warningText.ForeColor = Theme.Ink;
        _warningText.AutoSize = true;
        _warningText.Location = new Point(19, 40);
        _warning.SizeChanged += (_, _) => LayoutWarning();
        _warningText.SizeChanged += (_, _) => LayoutWarning();
        _warningAction.Location = new Point(18, 70);
        _warningAction.Click += (_, _) =>
        {
            if (_warningAction.Tag is "register-official") RegisterOfficialContent();
            else if (_warningAction.Tag is "laa")
            {
                using var dialog = new LaaAdvancedDialog(_shell);
                dialog.ShowDialog(this);
                RefreshView();
            }
            else if (_warningAction.Tag is "display")
            {
                using var dialog = new DisplaySettingsDialog(_shell.Host);
                dialog.ShowDialog(this);
                RefreshView();
            }
            else if (_warningAction.Tag is string key) _shell.NavigateTo(key);
        };
        _warning.Controls.AddRange([_warningTitle, _warningText, _warningAction]);

        _officialCard.Dock = DockStyle.Top;
        _officialCard.AutoSize = true;
        _officialCard.BackColor = Theme.Card;
        _officialCard.Padding = new Padding(18, 14, 18, 14);
        _officialCard.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.Border);
            e.Graphics.DrawRectangle(pen, 0, 0, _officialCard.Width - 1, _officialCard.Height - 1);
        };
        var officialTitle = Theme.Label("官方内容", Theme.H2);
        officialTitle.Dock = DockStyle.Top;
        var officialHint = Theme.Label("由 Steam 管理，不计入玩家模组；管理器不会卸载或改写。",
            Theme.Small, Theme.Muted);
        officialHint.Dock = DockStyle.Top;
        officialHint.Padding = new Padding(0, 2, 0, 6);
        _officialList.Dock = DockStyle.Top;
        _officialList.AutoSize = true;
        _officialList.FlowDirection = FlowDirection.TopDown;
        _officialList.WrapContents = false;
        _officialList.SizeChanged += (_, _) =>
        {
            foreach (var row in _officialList.Controls.OfType<Label>())
                row.MaximumSize = new Size(Math.Max(1, _officialList.ClientSize.Width - row.Margin.Horizontal), 0);
        };
        _officialCard.Controls.Add(_officialList);
        _officialCard.Controls.Add(officialHint);
        _officialCard.Controls.Add(officialTitle);

        root.Controls.Add(hero, 0, 0);
        // 提醒放在状态卡上面，小窗口不用滚动也能看到按钮。
        root.Controls.Add(_warning, 0, 1);
        root.Controls.Add(stats, 0, 2);
        root.Controls.Add(_officialCard, 0, 3);
        root.Controls.Add(BuildDetailsCard(), 0, 4);
        Controls.Add(root);
        _tertiaryAction = ToggleDetails;
        _tertiary.Text = "详细信息";
        _tertiaryAction = ToggleDetails;
    }

    private static Panel Tile(string title, Label value, Label sub)
    {
        var panel = Theme.CardPanel();
        panel.Dock = DockStyle.Fill;
        panel.Margin = new Padding(0, 0, 10, 0);
        var caption = Theme.Label(title, Theme.Small, Theme.Muted);
        caption.Location = new Point(16, 12);
        value.AutoSize = false;
        value.Font = Theme.Font(15, FontStyle.Bold);
        value.ForeColor = Theme.Ink;
        value.Location = new Point(16, 34);
        value.Size = new Size(190, 28);
        value.AutoEllipsis = true;
        sub.AutoSize = false;
        sub.Font = Theme.Small;
        sub.ForeColor = Theme.Muted;
        sub.Location = new Point(16, 67);
        sub.Size = new Size(210, 22);
        sub.AutoEllipsis = true;
        panel.Controls.AddRange([caption, value, sub]);
        panel.SizeChanged += (_,_) =>
        {
            value.Width = sub.Width = Math.Max(1,panel.ClientSize.Width-value.Left-8);
        };
        return panel;
    }

    private Panel BuildDetailsCard()
    {
        _details.Dock = DockStyle.Top;
        _details.AutoSize = true;
        _details.Visible = false;
        _details.BackColor = Theme.Card;
        _details.Padding = new Padding(18, 16, 18, 18);
        _details.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.Border);
            e.Graphics.DrawRectangle(pen, 0, 0, _details.Width - 1, _details.Height - 1);
        };
        var title = Theme.Label("详细信息", Theme.H2);
        title.Dock = DockStyle.Top;
        var hint = Theme.Label("安装位置、检测证据、原始计数和高级入口。默认不需要调整。",
            Theme.Small, Theme.Muted);
        hint.Dock = DockStyle.Top;
        hint.Padding = new Padding(0, 2, 0, 8);

        var form = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            ColumnCount = 3,
            RowCount = 0
        };
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 86));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 96));
        AddPathRow(form, "游戏目录", _gameCombo);
        AddPathRow(form, "用户数据", _userCombo);
        _gameEvidence.Dock = DockStyle.Top;
        _gameEvidence.AutoSize = true;
        _gameEvidence.Font = Theme.Small;
        _gameEvidence.ForeColor = Theme.Muted;
        _userEvidence.Dock = DockStyle.Top;
        _userEvidence.AutoSize = true;
        _userEvidence.Font = Theme.Small;
        _userEvidence.ForeColor = Theme.Muted;

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true, Padding = new Padding(0, 6, 0, 6) };
        buttons.Controls.Add(Theme.PrimaryButton("应用路径并扫描", async (_, _) => await ApplyPathsAsync()));
        buttons.Controls.Add(Theme.SecondaryButton("重新自动检测", async (_, _) => await RediscoverAsync()));
        buttons.Controls.Add(Theme.SecondaryButton("环境检查…", (_,_) =>
            Review.Show(this,Ui.T("环境检查…"),_shell.Host.CompatibilitySummary())));
        buttons.Controls.Add(Theme.SecondaryButton("检查存档依赖…", async (_,_) =>
        {
            var host=_shell.Host;
            if (host.Profile is null) { Theme.ShowError(this,Ui.T("请先确认游戏与用户目录。")); return; }
            using var choose=new OpenFileDialog { Title=Ui.T("检查存档依赖…"), Filter="DAO (*.das)|*.das",
                CheckFileExists=true,Multiselect=false,RestoreDirectory=true };
            if (choose.ShowDialog(this)!=DialogResult.OK) return;
            var path=choose.FileName;
            try
            {
                var inv=await host.ScanAsync();
                if (inv is null) return;
                var rows=await Task.Run(()=>Core.Detection.SaveAddIns.Read(path,inv));
                var report=Ui.T("按内部 ID 对照最新登记。多战役按 UID 汇总，不保证可读档。未修改存档。")+
                    Environment.NewLine+Environment.NewLine+
                    string.Join(Environment.NewLine, rows.Select(r=>$"{r.Uid}  ×{r.Records}   {Ui.T(r.Status)}"));
                Review.Show(this,Ui.T("检查存档依赖…"),report);
            }
            catch (Exception ex) { Theme.ShowError(this,Ui.T(ex.Message)); }
        }));
        buttons.Controls.Add(Theme.GhostButton("打开游戏目录", (_, _) => OpenFolder(_shell.Host.Profile?.GameRoot)));
        buttons.Controls.Add(Theme.GhostButton("打开用户目录", (_, _) => OpenFolder(_shell.Host.Profile?.UserRoot)));
        buttons.Controls.Add(Theme.SecondaryButton("游戏画面设置…", (_, _) =>
        {
            if (_shell.Host.Profile is null) { Theme.ShowError(this, "请先确认游戏与用户目录。"); return; }
            using var display = new DisplaySettingsDialog(_shell.Host);
            display.ShowDialog(this);
        }));
        buttons.Controls.Add(Theme.SecondaryButton("4GB 内存补丁…", (_, _) =>
        {
            if (_shell.Host.Profile is null)
            {
                Theme.ShowError(this, "请先确认游戏与用户目录。");
                return;
            }
            using var dialog = new LaaAdvancedDialog(_shell);
            dialog.ShowDialog(this);
        }));
        buttons.Controls.Add(Theme.GhostButton("设置与诊断", (_, _) => _shell.NavigateTo("history")));

        _rawMetrics.Dock = DockStyle.Top;
        _rawMetrics.AutoSize = true;
        _rawMetrics.Font = Theme.Small;
        _rawMetrics.ForeColor = Theme.Muted;
        _rawMetrics.Padding = new Padding(0, 4, 0, 4);
        _laaVerification.Dock = DockStyle.Top;
        _laaVerification.AutoSize = true;
        _laaVerification.Font = Theme.Small;
        _laaVerification.ForeColor = Theme.Muted;
        _laaVerification.Padding = new Padding(0, 4, 0, 0);
        _details.Controls.Add(_laaVerification);
        _details.Controls.Add(_rawMetrics);
        _details.Controls.Add(buttons);
        _details.Controls.Add(_userEvidence);
        _details.Controls.Add(_gameEvidence);
        _details.Controls.Add(form);
        _details.Controls.Add(hint);
        _details.Controls.Add(title);
        return _details;
    }

    private void AddPathRow(TableLayoutPanel form, string label, ComboBox combo)
    {
        var row = form.RowCount++;
        // 行高按 DPI 放大；之前固定 40px，在 125%/150% 缩放下“浏览…”按钮的字被挤得看不清。
        form.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        form.Controls.Add(Theme.Label(label, Theme.Font(9, FontStyle.Bold)), 0, row);
        Theme.StyleCombo(combo);
        combo.DropDownStyle = ComboBoxStyle.DropDown;
        combo.Dock = DockStyle.Fill;
        combo.Margin = new Padding(0, 4, 6, 4);
        form.Controls.Add(combo, 1, row);
        var browse = Theme.SecondaryButton("浏览…", (_, _) => BrowseInto(combo));
        browse.AutoSize = true; // 按文字撑开，任何缩放下都不会把字挤掉
        browse.Margin = new Padding(4, 3, 0, 3);
        browse.Padding = new Padding(8, 0, 8, 0);
        form.Controls.Add(browse, 2, row);
    }

    public void RefreshView()
    {
        var host = _shell.Host;
        var discovery = host.Discovery;
        var inv = host.Inventory;
        var profile = host.Profile;
        _siblingPackRoot = FindSiblingPack();

        if (_gameCombo.Items.Count == 0 && discovery is not null)
        {
            foreach (var c in discovery.GameCandidates) _gameCombo.Items.Add(c.Path);
            foreach (var c in discovery.UserCandidates) _userCombo.Items.Add(c.Path);
        }
        if (profile is not null)
        {
            _gameCombo.Text = profile.GameRoot;
            _userCombo.Text = profile.UserRoot;
        }
        var gameCand = discovery?.GameCandidates.FirstOrDefault(c =>
            c.Path.Equals(_gameCombo.Text.Trim(), StringComparison.OrdinalIgnoreCase));
        var userCand = discovery?.UserCandidates.FirstOrDefault(c =>
            c.Path.Equals(_userCombo.Text.Trim(), StringComparison.OrdinalIgnoreCase));
        _gameEvidence.Text = gameCand is null ? "手动路径，应用时复核" : gameCand.Evidence;
        _userEvidence.Text = userCand is null ? "手动路径，应用时复核" : userCand.Evidence;

        var validGames = discovery?.GameCandidates.Count(c => c.IsValid) ?? 0;
        var validUsers = discovery?.UserCandidates.Count(c => c.IsValid) ?? 0;
        var gameInstalled = profile is not null || validGames > 0;
        var userMissing = gameInstalled && profile is null && validUsers == 0;
        var multiple = profile is null && (validGames > 1 || validUsers > 1);
        var pendingRecovery = host.PendingTransactionCount();
        var collisions = (inv?.ResourceCollisions.Count ?? 0) +
                         (inv?.Language.UnknownOrMixed == true ? 1 : 0);
        var legacy = inv?.LegacyOwnershipCount ?? 0;
        var official = inv?.Mods.Where(m => m.IsOfficial).ToList() ?? [];
        // Translations (e.g. an override/3DM folder) are protected language content and
        // are shown under "当前语言", not counted as player mods.
        var mods = inv?.Mods.Where(m => !m.IsOfficial && !IsLanguageFolder(m) &&
                                        !ModsPage.IsDuplicateManagedDazip(m, inv))
            .GroupBy(m => m.AddInKeys.FirstOrDefault()?.Uid ?? m.ModId, StringComparer.OrdinalIgnoreCase).Count() ?? 0;
        var pendingSources = host.Packages.Count;
        var packRoot = host.PackRoot ?? host.Settings.PendingPackRoot ?? _siblingPackRoot;

        _gameState.Text = !gameInstalled ? "未安装" : userMissing ? "待首次启动" : "已就绪";
        _gameState.ForeColor = !gameInstalled ? Theme.Warn : userMissing ? Theme.Warn : Theme.Success;
        _gameSub.Text = !gameInstalled ? "尚未找到 Steam 终极版" :
            userMissing ? "还缺一次游戏启动" : "Steam 终极版已识别";
        var languageDisplay = inv?.Language.DisplayName ?? "—";
        if (languageDisplay.Length > 10)
            languageDisplay = languageDisplay.Split(" / ")[0];
        _languageState.Text = languageDisplay;
        _languageState.AccessibleDescription = inv?.Language.DisplayName ?? "";
        _languageState.Font = Theme.Font(11.5f, FontStyle.Bold);
        _languageSub.Text = inv?.Language.Managed == true ? "已由管理器跟踪" :
            inv?.Language.UnknownOrMixed == true ? "归属待确认" : "可随时切换";
        _pendingState.Text = pendingRecovery > 0 ? $"{pendingRecovery} 项恢复" :
            collisions > 0 ? Ui.F("{0} 项待确认", collisions) : Ui.T("无");
        _pendingState.ForeColor = pendingRecovery > 0 || collisions > 0 ? Theme.Warn : Theme.Success;
        _pendingSub.Text = legacy > 0 ? $"另有 {legacy} 条旧安装记录待核对" :
            pendingRecovery > 0 ? "先恢复，再继续安装" :
            collisions > 0 ? "查看冲突后再安装" : "可以开始";
        _modsState.Text = mods.ToString();
        var officialCount = official.Select(m => m.AddInKeys.FirstOrDefault()?.Uid ?? m.DisplayName)
            .Distinct().Count();
        _modsSub.Text = official.Count == 0
            ? Ui.F("{0} 个待安装", pendingSources)
            : Ui.F("官方 {0} · 待安装 {1}", officialCount, pendingSources);

        foreach (var label in new[] { _languageState, _pendingState, _modsState })
        {
            label.Font = Theme.Font(label == _languageState ? 11.5f : 15, FontStyle.Bold);
        }

        FillOfficial(official);
        _hasWarning = false;
        _warning.Visible = false;
        _primaryAction = null;
        _secondaryAction = null;

        if (pendingRecovery > 0)
        {
            SetWarning("需要先恢复上次中断的操作",
                "上次安装没有完成（可能是中途关机或程序被关闭）。管理器已停止改动文件，修复后才能继续安装。",
                "去历史与设置", "history");
            SetActions("去处理恢复", "查看详细信息", () => _shell.NavigateTo("history"), ToggleDetails);
            SetPill("需要恢复", Theme.DangerSoft, Theme.Danger);
            _heroTitle.Text = "先完成上一次操作";
            _heroText.Text = "上次安装没有完成。点下方按钮修复，游戏会回到安装前的状态。";
        }
        else if (!gameInstalled)
        {
            SetPill("未安装游戏", Theme.WarnSoft, Theme.Warn);
            _heroTitle.Text = "尚未安装《龙腾世纪：起源》终极版";
            _heroText.Text = "从 Steam 安装游戏后回来重新检测。管理器不会向猜测的目录写入文件，也可以先预读整合包。";
            SetActions("打开 Steam 安装游戏", "预读整合包…", OpenSteamStore, PreloadPack,
                "查看详细信息", ToggleDetails);
        }
        else if (userMissing)
        {
            SetPill("等待首次启动", Theme.WarnSoft, Theme.Warn);
            _heroTitle.Text = "还差一次游戏启动";
            _heroText.Text = "启动一次游戏，进入主菜单后退出；游戏会创建 BioWare 用户目录。然后点击“重新检测”。";
            SetActions("启动一次游戏", "重新检测", LaunchGame, async () => await RediscoverAsync(),
                "查看详细信息", ToggleDetails);
        }
        else if (multiple)
        {
            SetPill("需要确认位置", Theme.WarnSoft, Theme.Warn);
            _heroTitle.Text = "找到多个可用位置";
            _heroText.Text = "为避免装错，管理器不会自动选择。请在详细信息中确认游戏和用户数据目录。";
            SetActions("选择安装位置", "重新自动检测", ToggleDetails, async () => await RediscoverAsync());
        }
        else if (profile is null || inv is null)
        {
            SetPill("准备就绪", Theme.AccentSoft, Theme.AccentDark);
            _heroTitle.Text = "先检查一下游戏";
            _heroText.Text = "确认游戏目录后可开始盘点已有模组；扫描不会修改游戏。";
            SetActions("重新扫描", "查看详细信息", async () => await RediscoverAsync(), ToggleDetails);
        }
        else if (packRoot is not null)
        {
            SetPill("发现整合包", Theme.AccentSoft, Theme.AccentDark);
            _heroTitle.Text = "有整合包等着配置";
            _heroText.Text = "已找到同目录或上次预读的整合包。先检查游戏，再选择语言和玩法组件。";
            SetActions("配置整合包", "导入模组", () => _shell.NavigateTo("sharelang"),
                () => _shell.NavigateTo("mods"), "启动游戏", LaunchGame);
        }
        else if (collisions > 0 || inv.Language.UnknownOrMixed)
        {
            SetPill("有内容待确认", Theme.WarnSoft, Theme.Warn);
            _heroTitle.Text = "游戏已就绪，但有内容需要确认";
            _heroText.Text = "检测到同名资源或归属未确认的汉化。管理器会保护现有文件，不会擅自覆盖或移出。";
            SetActions("查看待处理项", "打开整合包", () => _shell.NavigateTo("mods"),
                () => _shell.NavigateTo("sharelang"), "启动游戏", LaunchGame);
        }
        else if (pendingSources > 0 || host.SelectedComponents.Count > 0)
        {
            SetPill("模组待安装", Theme.AccentSoft, Theme.AccentDark);
            _heroTitle.Text = "已导入模组，等待确认安装";
            _heroText.Text = "在模组页检查组件和冲突，生成预览后再写入；不会自动安装。";
            SetActions("查看待安装模组", "打开整合包", () => _shell.NavigateTo("mods"),
                () => _shell.NavigateTo("sharelang"), "启动游戏", LaunchGame);
        }
        else if (mods == 0)
        {
            SetPill("游戏已就绪", Theme.SuccessSoft, Theme.Success);
            _heroTitle.Text = "开始给游戏装第一个模组";
            _heroText.Text = "拖入 DAZIP/ZIP/7z/RAR，或打开别人做好的整合包。所有改动都可预览和撤销。";
            SetActions("导入模组", "打开整合包", () => _shell.NavigateTo("mods"),
                () => _shell.NavigateTo("sharelang"), "启动游戏", LaunchGame);
        }
        else
        {
            SetPill("游戏已就绪", Theme.SuccessSoft, Theme.Success);
            _heroTitle.Text = $"游戏已就绪 · 已装 {mods} 个模组";
            _heroText.Text = "可以直接启动游戏。想加新模组点「导入模组」；改了什么都能在「历史与设置」里撤销。";
            SetActions("启动游戏", "导入模组", LaunchGame, () => _shell.NavigateTo("mods"),
                "打开整合包", () => _shell.NavigateTo("sharelang"));
        }

        _rawMetrics.Text = inv is null
            ? "尚未扫描。"
            : $"App ID 47810  ·  AddIn 注册 {inv.AddIns.Count} 行  ·  USER 文件 {inv.Files.Count} 个  ·  " +
              $"7-Zip {host.SevenZipVersion}  ·  数据 {host.DataRoot}";
        var laaOff = false;
        if (profile is not null)
        {
            try
            {
                var laa = host.InspectLaa();
                laaOff = laa.Current.LargeAddressAware == false;
                _laaVerification.Text = "4GB/LAA：" +
                    (laa.Current.LargeAddressAware == true ? "已开启" :
                     laa.Current.LargeAddressAware == false ? "未开启" : "不可识别") +
                    (laa.VerifiedOriginal is { SteamVerified: true }
                        ? " · 有 Steam 实机证据"
                        : " · 无实机启动证据（自动写入关闭）");
                _laaVerification.ForeColor = laa.VerifiedOriginal is { SteamVerified: true }
                    ? Theme.Success : Theme.Muted;
            }
            catch { _laaVerification.Text = "4GB/LAA：状态读取失败"; }
        }
        else _laaVerification.Text = "4GB/LAA：确认路径后可检测";
        if (!_hasWarning && inv is not null)
        {
            var broken = inv.Mods.Count(m => m.Managed && (m.FilesMissing || m.ChangedCount > 0));
            if (broken > 0)
                SetWarning(Ui.F("{0} 个已管理模组有缺件或改动",broken),
                    Ui.T("请在模组页核对缺件与自定义改动，重新生成预览后再修复。"),Ui.T("查看模组"),"mods");
        }
        if (!_hasWarning && inv is not null && gameInstalled && !userMissing && laaOff) WarnMemoryPatch(inv);
        // 官方 DLC 文件在游戏目录里，但文档目录的登记丢了（常见于手动删过 Documents\BioWare）。
        if (!_hasWarning && profile is not null && gameInstalled && !userMissing)
        {
            try
            {
                var registration = new Core.AddIns.OfficialContentRegistrar().Check(profile);
                if (registration.MissingCount > 0)
                {
                    var names = string.Join("、", registration.MissingAddIns.Concat(registration.MissingOffers)
                        .Select(e => e.Title).Distinct().Take(4));
                    SetWarning(string.Format(Ui.T("有 {0} 个官方 DLC / 赠品没有登记"), registration.MissingCount),
                        Ui.T("文件在游戏目录里，但游戏不会加载它们，用过这些内容的旧存档会读不了。") +
                        names + (registration.MissingCount > 4 ? Ui.T(" 等") : ""),
                        Ui.T("一键登记"), "register-official");
                }
            }
            catch { /* 只是提示，读取失败不影响首页 */ }
        }
        if (!_hasWarning && profile is not null && gameInstalled && !userMissing) WarnDisplay(profile);
        _warning.BringToFront();
        Ui.ApplyTo(this);
    }

    /// <summary>重装游戏或 Steam 验证文件会把主程序换回原版；大材质还在时，读存档很容易用满 2GB 闪退。</summary>
    private void WarnMemoryPatch(InventorySnapshot inv)
    {
        const long heavy = 300L * 1024 * 1024;
        var size = inv.Files.Where(f => !f.IsOfficial &&
            f.RelativePath.Contains("override", StringComparison.OrdinalIgnoreCase)).Sum(f => f.Length);
        if (size < heavy) return;
        SetWarning("4GB 内存补丁没有开启，读存档时可能闪退",
            Ui.F("装了约 {0} GB 的材质等文件。重装游戏或用 Steam 验证文件后，补丁会失效，需要重新开启。",
                (size / 1073741824.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)),
            "4GB 内存补丁…", "laa");
    }

    /// <summary>只提醒还没选过画面方式的玩家；手动设定过的不再打扰。</summary>
    private void WarnDisplay(AppProfile profile)
    {
        if (_shell.Host.Settings.AutoDisplay is not null) return;
        try
        {
            var now = GameDisplaySettings.Read(profile.UserRoot);
            if (!now.Exists) return;
            var screen = DisplaySettingsDialog.ScreenResolution();
            var scale = DisplaySettingsDialog.ScalePercent();
            if (now.LooksLikeFirstRunDefault || (now.FullScreen == false && !now.Matches(screen.Width, screen.Height)))
                SetWarning("游戏分辨率和屏幕不一致",
                    Ui.F("游戏是 {0}×{1}，屏幕是 {2}×{3}。画面可能变形，鼠标也可能点不准。",
                        now.Width ?? 0, now.Height ?? 0, screen.Width, screen.Height),
                    "游戏画面设置…", "display");
            else if (now.FullScreen == false && scale > 100 && !_shell.Host.DpiCompat().IsEnabled)
                SetWarning("游戏画面可能超出屏幕",
                    Ui.F("Windows 缩放是 {0}%，游戏窗口会被再放大一次，可能只看到左上角。", scale),
                    "游戏画面设置…", "display");
        }
        catch { /* 只是提示，读取失败不影响首页 */ }
    }

    private bool IsLanguageFolder(InstalledModView m)
    {
        if (m.AddInKeys.Count > 0 || !m.Manual || m.RelativePaths.Count == 0) return false;
        if (_shell.Host.DisplayNames.ResolveOverrideFolder(m.DisplayName).IsLanguage) return true;
        return m.RelativePaths.All(p => p.EndsWith(".tlk", StringComparison.OrdinalIgnoreCase) ||
                                        p.EndsWith(".gfx", StringComparison.OrdinalIgnoreCase) ||
                                        p.EndsWith(".txt", StringComparison.OrdinalIgnoreCase));
    }

    private void FillOfficial(List<InstalledModView> official)
    {
        foreach (var control in _officialList.Controls.Cast<Control>().ToArray()) control.Dispose();
        _officialCard.Visible = official.Count > 0;
        if (official.Count == 0) return;
        var names = _shell.Host.DisplayNames;
        var groups = official.GroupBy(m =>
                m.AddInKeys.FirstOrDefault()?.Uid ?? m.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var shown = _officialExpanded ? groups : groups.Take(3).ToList();
        foreach (var group in shown)
        {
            var first = group.First();
            var uid = first.AddInKeys.FirstOrDefault()?.Uid ?? "";
            var resolved = names.ResolveAddIn(uid, first.DisplayName);
            var row = new Label
            {
                Text = Ui.ModName(resolved) + (resolved.Note is null ? "" : $"  ·  {Ui.T(resolved.Note)}"),
                AutoSize = true,
                Font = Theme.Font(9.2f),
                ForeColor = Theme.Muted,
                Margin = new Padding(3, 0, 3, 4),
                MaximumSize = new Size(Math.Max(1, _officialList.ClientSize.Width - 6), 0)
            };
            _officialList.Controls.Add(row);
        }
        if (groups.Count > 3)
        {
            var toggle = Theme.GhostButton(_officialExpanded ? "收起官方内容" : $"查看全部 {groups.Count} 项官方内容",
                (_, _) => { _officialExpanded = !_officialExpanded; FillOfficial(official); });
            _officialList.Controls.Add(toggle);
        }
    }

    private void SetPill(string text, Color back, Color fore)
    {
        _statePill.Text = text;
        _statePill.BackColor = back;
        _statePill.ForeColor = fore;
    }

    private void SetActions(string primary, string secondary, Action primaryAction,
        Action secondaryAction, string? tertiary = null, Action? tertiaryAction = null)
    {
        _primary.Text = primary;
        _primaryAction = primaryAction;
        _secondary.Text = secondary;
        _secondaryAction = secondaryAction;
        _tertiary.Text = tertiary ?? "详细信息";
        _tertiaryAction = tertiaryAction ?? ToggleDetails;
        _primary.Visible = true;
        _secondary.Visible = true;
        _tertiary.Visible = true;
    }

    private void RegisterOfficialContent()
    {
        var profile = _shell.Host.Profile;
        if (profile is null) return;
        if (MessageBox.Show(this,
                Ui.T("把游戏目录里的官方 DLC 和赠品登记到文档目录的 AddIns.xml / offers.xml。\n\n" +
                     "只补缺少的官方条目，已有内容和你装的模组不动；修改前自动备份。请先退出游戏。继续？"),
                Ui.T("登记官方 DLC"), MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;
        try
        {
            var result = new Core.AddIns.OfficialContentRegistrar().Register(profile, _shell.Host.DataRoot);
            _shell.Toast(Ui.T(result.Message));
            _ = _shell.Host.ScanAsync(null, CancellationToken.None).ContinueWith(_ =>
                BeginInvoke(() => _shell.RefreshAll()));
        }
        catch (Exception ex)
        {
            Theme.ShowError(this, Ui.T("登记没有完成，文件未改动：") + ex.Message);
        }
    }

    /// <summary>说明按实际宽度换行，按钮和卡片高度跟着文字走。</summary>
    private void LayoutWarning()
    {
        var width = Math.Max(1, _warning.ClientSize.Width - _warningText.Left * 2);
        if (_warningText.MaximumSize.Width != width) _warningText.MaximumSize = new Size(width, 0);
        _warningAction.Top = _warningText.Bottom + _warningTitle.Top / 2;
        var height = _warningAction.Bottom + _warningTitle.Top;
        if (_warning.Height == height) return;
        _warning.Height = height;
        _warning.Invalidate();
    }

    private void SetWarning(string title, string text, string actionText, string targetPage)
    {
        _hasWarning = true;
        _warning.Visible = true;
        _warningTitle.Text = title;
        _warningText.Text = text;
        _warningAction.Text = actionText;
        _warningAction.Tag = targetPage;
    }

    private void ToggleDetails()
    {
        _details.Visible = !_details.Visible;
        if (_details.Visible) _details.BringToFront();
    }

    private async Task ApplyPathsAsync()
    {
        var game = _gameCombo.Text.Trim().Trim('"');
        var user = _userCombo.Text.Trim().Trim('"');
        try
        {
            await _shell.RunBusyAsync("正在检查游戏和已装模组…", async (progress, ct) =>
            {
                _shell.Host.SetProfile(game, user);
                await _shell.Host.ScanAsync(progress, ct);
            });
            _shell.Toast("路径已保存，盘点完成。");
            _shell.RefreshAll();
        }
        catch (Exception ex)
        {
            Theme.ShowError(this, ex.Message, "路径无效");
        }
    }

    private async Task RediscoverAsync()
    {
        try
        {
            await _shell.RunBusyAsync("正在重新检测游戏与用户目录…", async (_, ct) =>
            {
                await _shell.Host.DiscoverAsync();
                if (_shell.Host.Profile is not null) await _shell.Host.ScanAsync(null, ct);
            }, canCancel: false);
            RefreshView();
            _shell.Toast("重新检测完成。");
        }
        catch (Exception ex)
        {
            Theme.ShowError(this, ex.Message);
        }
    }

    private void LaunchGame()
    {
        try
        {
            var result = _shell.Host.LaunchGame(_shell.Host.Settings.HighlighterEnabled);
            if (!result.Success)
            {
                Theme.ShowError(this, result.Message ?? result.ErrorCode ?? "启动失败", "启动未完成");
                return;
            }
            MessageBox.Show(this,
                Ui.T("已通过 Steam 请求启动。\n\n首次运行请进入主菜单后退出，再点击“重新检测”以建立 BioWare 用户目录。") +
                (_shell.Host.DisplayNote.Length > 0 ? "\n\n" + _shell.Host.DisplayNote : ""),
                "已请求启动", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            Theme.ShowError(this, ex.Message);
        }
    }

    private void OpenSteamStore()
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "https://store.steampowered.com/app/47810/Dragon_Age_Origins__Ultimate_Edition/",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            Theme.ShowError(this, ex.Message);
        }
    }

    private void PreloadPack()
    {
        try
        {
            using var dialog = new OpenFileDialog
            {
                Title = "预读分享整合包",
                Filter = "打包清单 (pack.json)|pack.json|整合包 ZIP (*.zip)|*.zip"
            };
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            string folder;
            if (Path.GetFileName(dialog.FileName).Equals("pack.json", StringComparison.OrdinalIgnoreCase))
                folder = Path.GetDirectoryName(dialog.FileName)!;
            else
            {
                folder = _shell.Host.ExtractPackZip(dialog.FileName)
                         ?? throw new InvalidDataException("无法读取整合包 ZIP。");
            }
            var pack = new PackService(_shell.Host.DataRoot, _shell.Host.ArchiveTool)
                .LoadAndValidate(folder, out var warnings);
            _shell.Host.Settings.PendingPackRoot = folder;
            _shell.Host.SaveSettings();
            var sb = new StringBuilder();
            sb.AppendLine($"整合包：{pack.PackId} · 版本 {pack.Version}");
            sb.AppendLine($"发布形式：{pack.Distribution}");
            sb.AppendLine($"组件：{pack.Components.Count} 个；语言选项：{pack.LanguageGroup.Options.Count} 个");
            if (warnings.Count > 0) sb.AppendLine("提示：" + string.Join("；", warnings));
            sb.AppendLine();
            sb.AppendLine("已记录位置。安装游戏后可从“整合包”继续，不会在预读时写入游戏。");
            MessageBox.Show(this, sb.ToString(), "整合包预读", MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            RefreshView();
        }
        catch (Exception ex)
        {
            Theme.ShowError(this, ex.Message, "预读失败");
        }
    }

    private void BrowseInto(ComboBox target)
    {
        using var dialog = new FolderBrowserDialog { Description = "选择目录", UseDescriptionForTitle = true };
        if (dialog.ShowDialog(this) == DialogResult.OK) target.Text = dialog.SelectedPath;
    }

    private void OpenFolder(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
        {
            Theme.ShowError(this, "目录不存在。");
            return;
        }
        try { Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true }); }
        catch (Exception ex) { Theme.ShowError(this, ex.Message); }
    }

    private static string? FindSiblingPack()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (var i = 0; i < 3 && dir is not null; i++, dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "pack.json"))) return dir.FullName;
        }
        return null;
    }
}
