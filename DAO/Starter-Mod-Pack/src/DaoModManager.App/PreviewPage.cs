using DaoModManager.Core.Auxiliary;
using DaoModManager.Core.Models;
using DaoModManager.Core.Planning;

namespace DaoModManager.App;

public sealed class PreviewPage : UserControl, IPage
{
    private readonly IShell _shell;
    private readonly Panel _empty = new();
    private readonly TableLayoutPanel _root = new();
    private readonly Label _title = new();
    private readonly Label _summary = new();
    private readonly Label _chips = new();
    private readonly DataGridView _conflicts = Theme.Grid();
    private readonly DataGridView _files = Theme.Grid();
    private readonly DataGridView _xml = Theme.Grid();
    private readonly FlowLayoutPanel _blockers = new();
    private readonly FlowLayoutPanel _special = new();
    private readonly FlowLayoutPanel _specFlow = new();
    private readonly CheckBox _applyDisplay = new();
    private Label? _specTitle;
    private readonly Button _apply = Theme.PrimaryButton("确认并应用");
    private readonly Button _resolve = Theme.SecondaryButton("解决冲突…");
    private readonly Button _rebuild = Theme.SecondaryButton("重新检查");
    private readonly CheckBox _confirmDafix = new();
    private readonly CheckBox _allowLoader = new();
    private readonly CheckBox _confirmProtected = new();
    private readonly FlowLayoutPanel _ftgPreset = new();
    private readonly RadioButton _ftgKeep = new();
    private readonly RadioButton _ftgRecommended = new();
    private readonly Label _ftgNote = new();

    public PreviewPage(IShell shell)
    {
        _shell = shell;
        BackColor = Theme.Canvas;
        BuildEmpty();
        BuildRoot();
        AutoScroll = true;
        Controls.Add(_root);
        SizeChanged += (_, _) => FitPreview();
        Controls.Add(_empty);
    }

    private void FitPreview()
    {
        if (_root.RowStyles.Count < 6) return;
        var fixedRows = _root.RowStyles.Cast<RowStyle>().Where(r => r.SizeType == SizeType.Absolute)
            .Sum(r => r.Height);
        var tables = _root.RowStyles.Cast<RowStyle>().Count(r => r.SizeType == SizeType.Percent);
        _root.Height = Math.Max(ClientSize.Height, (int)fixedRows + LogicalToDeviceUnits(180 * tables));
    }

    private void BuildEmpty()
    {
        _empty.Dock = DockStyle.Fill;
        _empty.BackColor = Theme.Canvas;
        var card = Theme.CardPanel();
        card.Size = new Size(620, 250);
        card.Anchor = AnchorStyles.None;
        var title = Theme.Label("还没有待应用的安装计划", Theme.Font(18, FontStyle.Bold));
        title.Location = new Point(28, 28);
        var body = Theme.Label(
            "请先在「整合包」页选择模组，或在「模组」页导入文件。" +
            "任何写入前都会显示新增、覆盖、移除、冲突与备份结果。",
            Theme.Body, Theme.Muted, false, 550);
        body.Location = new Point(30, 76);
        body.Height = 70;
        var goMods = Theme.PrimaryButton("去导入模组", (_, _) => _shell.NavigateTo("mods"));
        var goShare = Theme.SecondaryButton("导入分享整合包", (_, _) => _shell.NavigateTo("sharelang"));
        var buttonRow = new FlowLayoutPanel
        {
            Location = new Point(26, 166), AutoSize = true,
            FlowDirection = FlowDirection.LeftToRight, WrapContents = false
        };
        buttonRow.Controls.Add(goMods);
        buttonRow.Controls.Add(goShare);
        card.Controls.AddRange([title, body, buttonRow]);
        _empty.Controls.Add(card);
        _empty.Resize += (_, _) => card.Location = new Point(
            Math.Max(0, (_empty.Width - card.Width) / 2),
            Math.Max(0, (_empty.Height - card.Height) / 2));
    }

    private readonly ToolTip _tips = new();
    private readonly Button _applySpecial = Theme.SecondaryButton("应用确认并重新预览");

    private void BuildRoot()
    {
        _root.Dock = DockStyle.Top;
        _root.ColumnCount = 1;
        _root.RowCount = 6;
        _root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _root.RowStyles.Add(new RowStyle(SizeType.Absolute, 98));
        // 高度在 ShowPlan 里按内容计算（AutoSize 卡片对 Dock 子控件量不准，会裁掉确认框）。
        _root.RowStyles.Add(new RowStyle(SizeType.Absolute, 112));
        _root.RowStyles.Add(new RowStyle(SizeType.Percent, 25));
        _root.RowStyles.Add(new RowStyle(SizeType.Percent, 44));
        _root.RowStyles.Add(new RowStyle(SizeType.Percent, 31));
        _root.RowStyles.Add(new RowStyle(SizeType.Absolute, 56));

        var summaryCard = Theme.CardPanel();
        summaryCard.Dock = DockStyle.Fill;
        summaryCard.Margin = new Padding(0, 0, 0, 8);
        _title.Text = "安装计划";
        _title.Font = Theme.Font(15, FontStyle.Bold);
        _title.ForeColor = Theme.Ink;
        _title.AutoSize = true;
        _title.Location = new Point(18, 12);
        _summary.Font = Theme.Small;
        _summary.ForeColor = Theme.Muted;
        _summary.AutoSize = false;
        _summary.AutoEllipsis = true;
        _summary.Size = new Size(640, 18);
        _summary.Location = new Point(19, 42);
        _chips.Font = Theme.Font(8.5f, FontStyle.Bold);
        _chips.ForeColor = Theme.AccentDark;
        _chips.AutoSize = false;
        _chips.AutoEllipsis = true;
        _chips.Size = new Size(640, 19);
        _chips.Location = new Point(19, 64);
        var rightBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom, AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            FlowDirection = FlowDirection.LeftToRight, WrapContents = true
        };
        rightBar.Controls.AddRange([_rebuild, _resolve, _apply]);
        summaryCard.Controls.AddRange([_title, _summary, _chips, rightBar]);
        void ArrangeSummary()
        {
            var width = summaryCard.ClientSize.Width;
            if (width < 140) return;
            var margin = LogicalToDeviceUnits(12);
            _title.AutoSize = false;
            _title.AutoEllipsis = true;
            var top = margin;
            foreach (var line in new[] { _title, _summary, _chips })
            {
                line.SetBounds(margin, top, width - 2 * margin, line.Font.Height + 5);
                top = line.Bottom + 2;
            }
            var height = top + rightBar.Height + summaryCard.Padding.Bottom + summaryCard.Margin.Vertical + margin;
            if (Math.Abs(_root.RowStyles[0].Height - height) > 1)
            {
                _root.RowStyles[0].Height = height;
                FitPreview();
            }
        }
        summaryCard.ClientSizeChanged += (_, _) => ArrangeSummary();
        rightBar.SizeChanged += (_, _) => ArrangeSummary();
        _root.VisibleChanged += (_, _) => ArrangeSummary();
        _rebuild.Click += async (_, _) => await RebuildAsync(false);
        _resolve.Click += async (_, _) => await ResolveAsync();
        _apply.Click += async (_, _) => await ApplyAsync();

        var specialCard = Theme.CardPanel();
        specialCard.Dock = DockStyle.Fill;
        // Grows with its content: the fixed 112 px row cut off the confirm button.
        specialCard.Margin = new Padding(0, 0, 0, 8);
        specialCard.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.Warn);
            e.Graphics.DrawRectangle(pen, 0, 0, specialCard.Width - 1, specialCard.Height - 1);
        };
        var specTitle = Theme.Label("安装前确认", Theme.H3, Theme.Warn);
        specTitle.Dock = DockStyle.Top;
        _blockers.Dock = DockStyle.Top;
        _blockers.AutoSize = true;
        _blockers.FlowDirection = FlowDirection.TopDown;
        _blockers.WrapContents = false;
        _special.Dock = DockStyle.Top;
        _special.AutoSize = true;
        _special.FlowDirection = FlowDirection.LeftToRight;
        _special.WrapContents = true;
        Theme.StyleCheckBox(_confirmDafix);
        _confirmDafix.Text = "允许把 DAFix 装进游戏目录（bin_ship）";
        Theme.StyleCheckBox(_allowLoader);
        _allowLoader.Text = "允许替换来源不同的 dinput8.dll（高风险，会备份）";
        _allowLoader.ForeColor = Theme.Danger;
        Theme.StyleCheckBox(_confirmProtected);
        _confirmProtected.Text = "我已备份，允许保留手动安装的同名汉化文件";
        _applySpecial.Click += async (_, _) => await RebuildAsync(true);
        Theme.StyleCheckBox(_applyDisplay);
        // 首次启动的“全屏 800×600”在新电脑上会白屏卡住，所以默认勾选；确认框会列出它另外改动的文件。
        _applyDisplay.Checked = true;
        _special.Controls.AddRange([_confirmDafix, _allowLoader, _confirmProtected, _applySpecial]);

        _ftgPreset.AutoSize = true;
        _ftgPreset.Dock = DockStyle.Top;
        _ftgPreset.FlowDirection = FlowDirection.LeftToRight;
        _ftgPreset.WrapContents = true;
        _ftgPreset.Controls.Add(Theme.Label("FtG 字号：", Theme.Font(9, FontStyle.Bold)));
        Theme.StyleCheckBox(_ftgKeep);
        _ftgKeep.Text = "保留现有字号";
        _ftgKeep.Checked = true;
        _ftgKeep.AutoCheck = false;
        _ftgKeep.Click += (_, _) => SelectFtgPreset();
        Theme.StyleCheckBox(_ftgRecommended);
        _ftgRecommended.Text = "推荐双语字号（NPC 字幕 16 / 玩家选项 16，随分辨率缩放）";
        _ftgRecommended.AutoCheck = false;
        _ftgRecommended.Click += (_, _) => SelectFtgPreset();
        _ftgNote.Font = Theme.Small;
        _ftgNote.ForeColor = Theme.Muted;
        _ftgNote.AutoSize = false;
        _ftgNote.Height = 34;
        _ftgNote.Width = 930;
        _ftgPreset.Controls.AddRange([_ftgKeep, _ftgRecommended, _ftgNote]);
        _ftgPreset.Visible = false;
        // 一列从上往下排，内容在 RefreshView 里按需放进来，超出时可以滚动。
        _specTitle = specTitle;
        _specFlow.Dock = DockStyle.Fill;
        _specFlow.FlowDirection = FlowDirection.TopDown;
        _specFlow.WrapContents = false;
        _specFlow.AutoScroll = true;
        _specFlow.BackColor = Color.Transparent;
        specTitle.Dock = DockStyle.None;
        specTitle.Margin = new Padding(0, 0, 0, 6);
        _specFlow.Controls.Add(specTitle);
        specialCard.Controls.Add(_specFlow);

        var conflictCard = Theme.CardPanel();
        conflictCard.Dock = DockStyle.Fill;
        conflictCard.Margin = new Padding(0, 0, 0, 8);
        var conflictTitle = Theme.Label("同名文件冲突", Theme.H3);
        conflictTitle.Dock = DockStyle.Top;
        ConfigureConflictGrid();
        conflictCard.Controls.Add(_conflicts);
        conflictCard.Controls.Add(conflictTitle);

        var filesCard = Theme.CardPanel();
        filesCard.Dock = DockStyle.Fill;
        filesCard.Margin = new Padding(0, 0, 0, 8);
        var filesTitle = Theme.Label("文件变更（新增 · 覆盖 · 移除 · 无操作）", Theme.H3);
        filesTitle.Dock = DockStyle.Top;
        ConfigureFileGrid();
        filesCard.Controls.Add(_files);
        filesCard.Controls.Add(filesTitle);

        var xmlCard = Theme.CardPanel();
        xmlCard.Dock = DockStyle.Fill;
        xmlCard.Margin = new Padding(0);
        var xmlTitle = Theme.Label("模组登记变更", Theme.H3);
        xmlTitle.Dock = DockStyle.Top;
        ConfigureXmlGrid();
        xmlCard.Controls.Add(_xml);
        xmlCard.Controls.Add(xmlTitle);

        var footer = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false, Padding = new Padding(0, 10, 0, 0)
        };
        footer.Controls.Add(Theme.GhostButton("← 返回模组页修改组件", (_, _) => _shell.NavigateTo("mods")));
        footer.Controls.Add(Theme.GhostButton("查看历史与恢复", (_, _) => _shell.NavigateTo("history")));
        _root.Controls.Add(summaryCard, 0, 0);
        _root.Controls.Add(specialCard, 0, 1);
        _root.Controls.Add(conflictCard, 0, 2);
        _root.Controls.Add(filesCard, 0, 3);
        _root.Controls.Add(xmlCard, 0, 4);
        _root.Controls.Add(footer, 0, 5);
    }

    private void ConfigureConflictGrid()
    {
        _conflicts.AutoGenerateColumns = false;
        _conflicts.Columns.Clear();
        _conflicts.Columns.Add(new DataGridViewTextBoxColumn { Name = "Kind", HeaderText = "类型", FillWeight = 16 });
        _conflicts.Columns.Add(new DataGridViewTextBoxColumn { Name = "Resource", HeaderText = "资源/路径", FillWeight = 30 });
        _conflicts.Columns.Add(new DataGridViewTextBoxColumn { Name = "Priority", HeaderText = "优先级", FillWeight = 18 });
        _conflicts.Columns.Add(new DataGridViewTextBoxColumn { Name = "Decision", HeaderText = "决定", FillWeight = 22 });
        _conflicts.Columns.Add(new DataGridViewTextBoxColumn { Name = "Detail", HeaderText = "参与内容", FillWeight = 40 });
        Theme.FitColumns(_conflicts);
    }

    private void ConfigureFileGrid()
    {
        _files.AutoGenerateColumns = false;
        _files.Columns.Clear();
        _files.Columns.Add(new DataGridViewTextBoxColumn { Name = "Action", HeaderText = "操作", FillWeight = 9 });
        _files.Columns.Add(new DataGridViewTextBoxColumn { Name = "Root", HeaderText = "位置", FillWeight = 13 });
        _files.Columns.Add(new DataGridViewTextBoxColumn { Name = "Path", HeaderText = "文件", FillWeight = 42 });
        _files.Columns.Add(new DataGridViewTextBoxColumn { Name = "Before", HeaderText = "旧 SHA-256", FillWeight = 16 });
        _files.Columns.Add(new DataGridViewTextBoxColumn { Name = "After", HeaderText = "新 SHA-256", FillWeight = 16 });
        _files.Columns.Add(new DataGridViewTextBoxColumn { Name = "Source", HeaderText = "来自", FillWeight = 22 });
        _files.Columns.Add(new DataGridViewTextBoxColumn { Name = "Note", HeaderText = "说明", FillWeight = 32 });
        // Hashes stay in the plan and in each row's tooltip; hidden by default because a
        // first-time player cannot act on them and they pushed the path column off-screen.
        _files.Columns["Before"]!.Visible = false;
        _files.Columns["After"]!.Visible = false;
        Theme.FitColumns(_files);
    }

    private void ConfigureXmlGrid()
    {
        _xml.AutoGenerateColumns = false;
        _xml.Columns.Clear();
        _xml.Columns.Add(new DataGridViewTextBoxColumn { Name = "Uid", HeaderText = "模组", FillWeight = 25 });
        _xml.Columns.Add(new DataGridViewTextBoxColumn { Name = "Campaign", HeaderText = "战役", FillWeight = 20 });
        _xml.Columns.Add(new DataGridViewTextBoxColumn { Name = "Before", HeaderText = "原来", FillWeight = 12 });
        _xml.Columns.Add(new DataGridViewTextBoxColumn { Name = "After", HeaderText = "之后", FillWeight = 12 });
        _xml.Columns.Add(new DataGridViewTextBoxColumn { Name = "Note", HeaderText = "说明", FillWeight = 50 });
        Theme.FitColumns(_xml);
    }

    public void RefreshView()
    {
        var plan = _shell.Host.Plan;
        try
        {
            _empty.Visible = plan is null;
            _root.Visible = plan is not null;
            if (plan is null)
            {
                Ui.ApplyTo(this);
                return;
            }
            var installs = plan.FileOps.Count(o => o.Action is FileAction.Add or FileAction.Replace);
            var removes = plan.FileOps.Count(o => o.Action == FileAction.Remove);
            var noops = plan.FileOps.Count(o => o.Action == FileAction.NoOp);
            _title.Text = plan.Title;
            _summary.Text = Ui.Language == UiLanguage.English
                ? $"Plan {plan.PlanId} · Add/replace {installs} · Remove {removes} · No-op {noops} · " +
                  $"XML changed {(plan.XmlFiles.Any(x => x.Changed) ? "yes" : "no")} · Sources {plan.SourceHashes.Count}"
                : $"将新增或覆盖 {installs} 个文件 · 移出 {removes} 个 · 不变 {noops} 个 · " +
                  $"模组注册{(plan.XmlFiles.Any(x => x.Changed) ? "有变化" : "不变")} · " +
                  $"来自 {plan.SourceHashes.Count} 个模组文件";
            // Technical identifiers stay available on hover instead of in the headline.
            _summary.AccessibleDescription = plan.PlanId;
            _tips.SetToolTip(_summary, $"{Ui.T("计划编号")}: {plan.PlanId}");
            var languageName = Ui.Translate(LanguageModeIds.Parse(plan.LanguageMode).DisplayNameOrId());
            var componentText = plan.SelectedComponents.Count == 0
                ? Ui.T("无")
                : string.Join(Ui.T("、"), plan.SelectedComponents.Take(6).Select(id =>
                    Ui.ModName(_shell.Host.DisplayNames.ResolveComponent(id, "", id))));
            _chips.Text = Ui.Language == UiLanguage.English
                ? $"Language: {languageName}   ·   Components: {componentText}" +
                  (plan.TotalBytes > 0 ? $"   ·   ~{plan.TotalBytes / 1024.0 / 1024.0:0.0} MiB" : "")
                : $"语言：{languageName}   ·   组件：{componentText}" +
                  (plan.TotalBytes > 0 ? $"   ·   约 {plan.TotalBytes / 1024.0 / 1024.0:0.0} MiB" : "");
            _tips.SetToolTip(_chips, _chips.Text);
            var isFtgPlan = plan.FileOps.Any(o =>
                                 o.RelativePath.Contains("FTG_UIMOD", StringComparison.OrdinalIgnoreCase)) ||
                             plan.SelectedComponents.Any(c =>
                                 c.Contains("FTG_UIMOD", StringComparison.OrdinalIgnoreCase));
            isFtgPlan &= !plan.IsIntegrityCheckOnly;
            _ftgPreset.Visible = isFtgPlan;
            _root.RowStyles[1].Height = isFtgPlan ? 156f : 112f;
            if (isFtgPlan)
            {
                var status = new FtgFontPresetService().Describe();
                _ftgKeep.Enabled = true;
                _ftgRecommended.Enabled = status.Available;
                _ftgKeep.Checked = true;
                _ftgRecommended.Checked = false;
                _ftgNote.Text = Ui.T(status.Message);
            }
            var blocking = plan.Blockers.Count > 0 ||
                           plan.Conflicts.Any(c => c.Blocking && string.IsNullOrEmpty(c.ChosenSha256));
            _apply.Text = Ui.T(plan.IsIntegrityCheckOnly ? "重新核对完整性" : "确认并应用");
            _apply.Enabled = !blocking && !_shell.Host.IsApplying;
            _apply.BackColor = _apply.Enabled ? Theme.AccentDark : Color.FromArgb(190, 183, 172);
            _resolve.Enabled = plan.Conflicts.Any(c => c.Kind != "same_copy");
            _rebuild.Enabled = !string.Equals(plan.Kind, "laa-4gb", StringComparison.OrdinalIgnoreCase);

            _conflicts.Rows.Clear();
            foreach (var c in plan.Conflicts)
            {
                var decision = !string.IsNullOrEmpty(c.ChosenSha256)
                    ? (c.Decision == "keep-existing" ? Ui.T("保持现有") : Ui.T("选择 ") + c.ChosenSha256[..12] + "…")
                    : c.Blocking ? Ui.T("需要选择") : Ui.T("相同内容，无需处理");
                var index = _conflicts.Rows.Add(KindLabel(c.Kind), c.ResourceKey,
                    c.PriorityKnown ? Ui.T("已知") : Ui.T("未知"),
                    decision,
                    string.Join(Ui.T("；"), c.Candidates.Take(3).Select(x =>
                        (x.IsInstalled ? Ui.T("现有:") : Ui.T("新:")) + x.Path)));
                _conflicts.Rows[index].Tag = c;
                if (c.Blocking && string.IsNullOrEmpty(c.ChosenSha256))
                    _conflicts.Rows[index].DefaultCellStyle.ForeColor = Theme.Danger;
            }
            if (plan.Conflicts.Count == 0)
            {
                // An empty grid with only headers read as "something failed to load".
                var none = _conflicts.Rows.Add(Ui.T("无"), Ui.T(plan.IsIntegrityCheckOnly
                    ? "文件与注册已一致，无需安装。" : "没有发现冲突，可以直接应用。"), "", "", "");
                _conflicts.Rows[none].DefaultCellStyle.ForeColor = Theme.Success;
            }

            _blockers.Controls.Clear();
            foreach (var b in plan.Blockers.Take(8))
            {
                _blockers.Controls.Add(Theme.WrapLabel($"{Ui.T(b.Message)}" +
                                                   (b.RelativePath is null ? "" : "  ·  " + b.RelativePath),
                    Theme.Small, Theme.Danger, 900));
            }
            foreach (var note in plan.Notes.OrderByDescending(n=>n.Contains("无友伤",StringComparison.Ordinal))
                .Where(n => n.Contains("无友伤",StringComparison.Ordinal) || n.Contains("不部署", StringComparison.Ordinal) ||
                                                       n.StartsWith("未登记的 DLC", StringComparison.Ordinal) ||
                                                       n.Contains("受保护", StringComparison.Ordinal)).Take(6))
                _blockers.Controls.Add(Theme.WrapLabel(Ui.Note(note), Theme.Small, Theme.Warn, 900));
            if (plan.Blockers.Count == 0)
                _blockers.Controls.Add(Theme.Label(Ui.T(plan.IsIntegrityCheckOnly
                    ? "所选文件核对无误，没有改动任何东西。"
                    : "没有问题，可以安装。安装前会再核对一次文件和磁盘空间，并确认游戏已退出。"),
                    Theme.Small, Theme.Success));

            _confirmDafix.Checked = _shell.Host.DafixConsent;
            _allowLoader.Checked = _shell.Host.AllowDafixLoader;
            _confirmProtected.Checked = _shell.Host.ProtectedOverride;
            // 注意：不能读 Control.Visible 来做判断——父控件没显示时它总是 false，
            // 之前就是因此确认框一直不出现，“确认并应用”一直是灰的。
            // 只在真的需要时出现：游戏目录里已有来源不同的 dinput8.dll 才问是否替换。
            var showLoader = plan.Blockers.Any(b => b.Code is "DAFIX_LOADER_CONFLICT" or "DAFIX_EXISTING_FILE");
            var showProtected = plan.Blockers.Any(b => b.Code == "PROTECTED_RESOURCE") ||
                                plan.RequiresProtectedOverride;
            // 整合包与单装均需用户授权。只有计划里仍有 DAFix 阻塞项时才显示确认框。
            var showDafix = plan.Blockers.Any(b => b.Code.StartsWith("DAFIX", StringComparison.Ordinal));
            var showButton = showDafix || showLoader || showProtected;
            var scale = DeviceDpi / 96f;
            var width = Math.Max(400, _specFlow.ClientSize.Width > 0
                ? _specFlow.ClientSize.Width - (int)(24 * scale)
                : ClientSize.Width - (int)(320 * scale));
            _specFlow.SuspendLayout();
            _specFlow.Controls.Clear();
            if (_specTitle is not null) _specFlow.Controls.Add(_specTitle);
            foreach (var line in _blockers.Controls.OfType<Label>().ToList())
            {
                line.AutoSize = true;
                line.MaximumSize = new Size(width, 0);
                line.Margin = new Padding(0, 0, 0, 4);
                _specFlow.Controls.Add(line);
            }
            if (isFtgPlan)
            {
                _ftgPreset.Dock = DockStyle.None;
                _ftgPreset.MaximumSize = new Size(width, 0);
                _ftgPreset.Visible = true;
                _specFlow.Controls.Add(_ftgPreset);
            }
            foreach (var (control, show) in new (Control, bool)[]
                     {
                         (_confirmDafix, showDafix), (_allowLoader, showLoader),
                         (_confirmProtected, showProtected), (_applySpecial, showButton)
                     })
            {
                if (!show) continue;
                control.Visible = true;
                control.Margin = new Padding(0, 2, 0, 4);
                if (control is CheckBox cb) { cb.AutoSize = true; cb.MaximumSize = new Size(width, 0); }
                _specFlow.Controls.Add(control);
            }
            // 画面设置：游戏还是首次启动的“全屏 800×600”（或还没生成设置）时，推荐安装后一起改掉。
            var display = _shell.Host.Profile is null || plan.IsIntegrityCheckOnly ? null
                : Core.Display.GameDisplaySettings.Read(_shell.Host.Profile.UserRoot);
            if (display is { LooksLikeFirstRunDefault: true })
            {
                var screen = DisplaySettingsDialog.ScreenResolution();
                _applyDisplay.Text = string.Format(Ui.T(
                    "安装后把游戏画面设为窗口模式 {0}×{1}（推荐，避免白屏卡住）"),
                    screen.Width, screen.Height);
                _applyDisplay.AutoSize = true;
                _applyDisplay.MaximumSize = new Size(width, 0);
                _applyDisplay.Visible = true;
                _specFlow.Controls.Add(_applyDisplay);
            }
            _specFlow.ResumeLayout(true);
            var needed = (int)(40 * scale) + _specFlow.Controls.Cast<Control>()
                .Sum(c => c.GetPreferredSize(new Size(width, 0)).Height + c.Margin.Vertical);
            _root.RowStyles[1].Height = Math.Clamp(needed, (int)(112 * scale), (int)(360 * scale));
            // Give the space to the file list when there is nothing to show in the
            // conflict / registration cards.
            var conflictsRow = _root.RowStyles[2];
            var xmlRow = _root.RowStyles[4];
            if (plan.Conflicts.Count == 0)
            {
                conflictsRow.SizeType = SizeType.Absolute;
                conflictsRow.Height = LogicalToDeviceUnits(126);
            }
            else { conflictsRow.SizeType = SizeType.Percent; conflictsRow.Height = 25; }
            if (plan.XmlOps.Count == 0)
            {
                xmlRow.SizeType = SizeType.Absolute;
                xmlRow.Height = 0;
            }
            else { xmlRow.SizeType = SizeType.Percent; xmlRow.Height = 31; }
            _xml.Parent!.Visible = plan.XmlOps.Count > 0;

            _files.Rows.Clear();
            foreach (var op in plan.FileOps.OrderBy(o => o.Action).ThenBy(o => o.RelativePath))
            {
                var from = op.ComponentId is null
                    ? op.SourceId ?? ""
                    : Ui.ModName(_shell.Host.DisplayNames.ResolveComponent(op.ComponentId, "", op.ComponentId));
                var index = _files.Rows.Add(ActionLabel(op.Action),
                    op.Root == RootKind.User ? Ui.T("文档目录") : Ui.T("游戏目录"),
                    op.RelativePath,
                    op.BeforeSha256 is null ? "—" : op.BeforeSha256[..12] + "…",
                    op.AfterSha256 is null ? "—" : op.AfterSha256[..12] + "…",
                    from,
                    op.Note is not null ? Ui.T(op.Note) : (op.Protected ? Ui.T("受保护资源") : ""));
                _files.Rows[index].Tag = op;
                var tip = $"{op.RelativePath}\nSHA-256 {Ui.T("原")}: {op.BeforeSha256 ?? "—"}\nSHA-256 {Ui.T("新")}: {op.AfterSha256 ?? "—"}";
                foreach (DataGridViewCell cell in _files.Rows[index].Cells) cell.ToolTipText = tip;
                _files.Rows[index].DefaultCellStyle.ForeColor = op.Action switch
                {
                    FileAction.Add => Theme.Success,
                    FileAction.Replace => Theme.Warn,
                    FileAction.Remove => Theme.Danger,
                    _ => Theme.Muted
                };
            }

            foreach (var file in plan.XmlFiles.Where(x => x.Changed))
                _files.Rows.Add(Ui.T("注册变更"), Ui.T("文档目录"), file.RelativePath,
                    file.BeforeSha256 ?? "—", file.ProjectedAfterSha256 ?? "—", "XML", Ui.T("随安装一起撤销"));
            FitPreview();
            _xml.Rows.Clear();
            foreach (var op in plan.XmlOps.OrderBy(o => o.Key.Uid).ThenBy(o => o.Key.ExtendedModuleUid))
            {
                _xml.Rows.Add(
                    Ui.ModName(_shell.Host.DisplayNames.ResolveAddIn(op.Key.Uid, op.Key.Uid)) +
                    (string.Equals(Ui.ModName(_shell.Host.DisplayNames.ResolveAddIn(op.Key.Uid, op.Key.Uid)), op.Key.Uid,
                        StringComparison.OrdinalIgnoreCase) ? "" : $" ({op.Key.Uid})"),
                    op.Key.ExtendedModuleUid switch
                    {
                        "Single Player" => Ui.T("本篇"),
                        "DAO_PRC_EP_1" => Ui.T("觉醒"),
                        "" => "—",
                        var other => Ui.ModName(_shell.Host.DisplayNames.ResolveAddIn(other, other))
                    },
                    op.BeforeExists ? (op.BeforeEnabled ? Ui.T("启用") : XmlDisabled()) : Ui.T("不存在"),
                    op.AfterEnabled ? Ui.T("启用") : XmlDisabled(),
                    op.Note ?? "");
            }
        }
        finally { }
        Ui.ApplyTo(this);
    }

    private void SelectFtgPreset()
    {
        var status = new FtgFontPresetService().Validate(FtgFontPreset.RecommendedBilingual);
        if (!status.Available)
        {
            _ftgRecommended.Checked = false;
            _ftgKeep.Checked = true;
            _ftgNote.Text = Ui.T(status.Message);
            return;
        }
        _ftgRecommended.Checked = true;
        _ftgKeep.Checked = false;
        _ftgNote.Text = Ui.T(status.Message);
    }

    private static string XmlDisabled() =>
        Ui.Language == UiLanguage.English ? "Disabled" : "关闭";

    private static string ActionLabel(FileAction action) => action switch
    {
        FileAction.Add => Ui.T("新增"),
        FileAction.Replace => Ui.T("覆盖"),
        FileAction.Remove => Ui.T("移除"),
        _ => Ui.T("无操作")
    };

    private static string KindLabel(string kind) => kind switch
    {
        "target_collision" => Ui.T("写冲突"),
        "resource_content" => Ui.T("同名异内容"),
        "intra_package_same_name" => Ui.T("包内重名"),
        "same_copy" => Ui.T("相同副本"),
        "protected_resource" => Ui.T("受保护汉化"),
        _ => kind
    };

    private async Task ResolveAsync()
    {
        var plan = _shell.Host.Plan;
        // 相同副本（内容一字不差）不需要玩家选择，不放进对话框。
        var toDecide = plan?.Conflicts.Where(c => c.Kind != "same_copy").ToList();
        if (plan is null || toDecide is null || toDecide.Count == 0)
        {
            if (plan is not null && plan.Conflicts.Count > 0)
                _shell.Toast("这些只是内容完全相同的副本，无需选择。");
            return;
        }
        using var dialog = new ConflictResolutionDialog(toDecide, _shell.Host.Resolutions);
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        var dropped = ComponentHealth.DroppedBy(toDecide, dialog.Decisions);
        if (dropped.Count > 0)
        {
            var lines = string.Join("\n", dropped.Select(d => "· " +
                Ui.F("{0}：有 {1} 个文件不会装进去", _shell.Host.ComponentName(d.Key), d.Value)));
            if (MessageBox.Show(this, Ui.F("按这样选，下面的模组会缺文件，功能可能不完整或不生效：\n\n{0}\n\n仍然这样选吗？", lines),
                    Ui.T("有模组装不完整"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        }
        _shell.Host.Resolutions.Clear();
        foreach (var kv in dialog.Decisions) _shell.Host.Resolutions[kv.Key] = kv.Value;
        _shell.Host.SaveProfileState();
        await RebuildAsync(false);
    }

    private async Task RebuildAsync(bool includeSpecial)
    {
        try
        {
            if (includeSpecial)
            {
                _shell.Host.DafixConsent = _confirmDafix.Checked;
                _shell.Host.AllowDafixLoader = _allowLoader.Checked;
                _shell.Host.ProtectedOverride = _confirmProtected.Checked;
            }
            await _shell.RunBusyAsync("正在重新生成计划…", async (_, _) =>
            {
                await _shell.Host.RebuildPlanAsync();
            }, canCancel: false);
            RefreshView();
            _shell.Toast("计划已重新生成。");
        }
        catch (Exception ex)
        {
            Theme.ShowError(this, ex.Message, "无法重新预览");
        }
    }

    private string ApplyOptionalDisplay(bool requested)
    {
        var displayNote = "";
        if (requested && _shell.Host.Profile is not null)
        {
            try
            {
                var screen = DisplaySettingsDialog.ScreenResolution();
                _shell.Host.ApplyAutoDisplay();
                displayNote = "\n" + string.Format(Ui.T("游戏画面已设为窗口模式 {0}×{1}。"), screen.Width, screen.Height);
            }
            catch (Exception ex)
            {
                displayNote = "\n" + Ui.T("画面设置没有写入：") + ex.Message;
            }
        }
        return displayNote;
    }

    private async Task ApplyAsync()
    {
        var plan = _shell.Host.Plan;
        if (plan is null) return;
        if (plan.Blockers.Count > 0 || plan.Conflicts.Any(c => c.Blocking && string.IsNullOrEmpty(c.ChosenSha256)))
        {
            Theme.ShowError(this, "还有问题没处理完，暂时不能安装。", "不能应用");
            return;
        }
        var displayRequested = _applyDisplay.Parent == _specFlow && _applyDisplay.Checked;
        var summary = Ui.F("事务将改动 {0} 个文件，其中 {1} 个是注册文件。覆盖前会备份。",
            plan.FileOps.Count(o => o.Action != FileAction.NoOp) + plan.XmlFiles.Count(x => x.Changed),
            plan.XmlFiles.Count(x => x.Changed));
        if (displayRequested)
            summary += "\n\n" + Ui.T("另写 Settings/DragonAge.ini 和当前用户的 DPI 兼容设置。它们独立于安装撤销。");
        summary += "\n\n" + Ui.T("现在开始安装吗？");
        if (!plan.IsIntegrityCheckOnly && MessageBox.Show(this, summary, "确认应用", MessageBoxButtons.YesNo,
                MessageBoxIcon.Question) != DialogResult.Yes) return;
        try
        {
            ApplyResult? result = null;
            await _shell.RunBusyAsync(plan.IsIntegrityCheckOnly ? "正在核对完整性…" :
                "正在安装（取消会自动恢复）…", async (progress, ct) =>
            {
                result = await _shell.Host.ApplyPlanAsync(plan, progress, ct);
            }, canCancel: true);
            if (result is null) return;
            if (result.Success)
            {
                if (result.TransactionId is null)
                {
                    _shell.Toast(Ui.T(result.Message ?? "完整性校对通过。所选文件和注册已一致，无需安装。"));
                    return;
                }
                var displayNote = ApplyOptionalDisplay(displayRequested);
                using var done = new PostInstallDialog(_shell,
                    result.Message + displayNote + "\n记录编号：" + result.TransactionId);
                done.ShowDialog(this);
                if (!done.Navigated) _shell.NavigateTo("overview");
                _shell.RefreshAll();
            }
            else if (result.ErrorCode == "GAME_RUNNING")
            {
                var wait = MessageBox.Show(this,
                    "游戏正在运行，写入已推迟。\n\n等待游戏完全退出后自动继续吗？" +
                    "（最多等待 15 分钟；等待期间不会写入任何文件）",
                    "延后写入", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
                if (wait == DialogResult.Yes)
                {
                    ApplyResult? retry = null;
                    await _shell.RunBusyAsync("等待游戏退出后安装…",
                        async (progress, ct) =>
                            retry = await _shell.Host.ApplyPlanAsync(plan, progress, ct, waitForGameExit: true),
                        canCancel: false);
                    if (retry?.Success == true)
                    {
                        using var done = new PostInstallDialog(_shell,
                            retry.Message + ApplyOptionalDisplay(displayRequested && retry.TransactionId is not null) + "\n记录编号：" + retry.TransactionId);
                        done.ShowDialog(this);
                        if (!done.Navigated) _shell.NavigateTo("overview");
                        _shell.RefreshAll();
                        return;
                    }
                    Theme.ShowError(this, retry?.ErrorCode + "：" + retry?.Message, "仍未写入");
                }
            }
            else
            {
                Theme.ShowError(this,
                    $"[{result.ErrorCode}] {result.Message}" +
                    (result.AffectedFiles.Count > 0 ? "\n\n受影响：" + string.Join("\n", result.AffectedFiles) : ""),
                    "未完成");
                if (result.ErrorCode == "RECOVERY_REQUIRED") _shell.NavigateTo("history");
            }
        }
        catch (Exception ex)
        {
            Theme.ShowError(this, ex.Message, "安装失败");
        }
    }
}

internal static class LanguageDisplayExtensions
{
    public static string DisplayNameOrId(this LanguageMode mode) =>
        mode == LanguageMode.KeepExisting ? LanguageModeIds.DisplayName(mode) : LanguageModeIds.DisplayName(mode);
}
