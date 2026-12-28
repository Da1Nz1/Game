using DaoModManager.Core.AddIns;
using DaoModManager.Core.Display;
using DaoModManager.Core.Models;
using DaoModManager.Core.Sources;
using DaoModManager.Core.Util;

namespace DaoModManager.App;

public sealed class ModsPage : UserControl, IPage
{
    private readonly IShell _shell;
    private readonly DataGridView _mods = Theme.Grid();
    private readonly DataGridView _official = Theme.Grid();
    private readonly TextBox _search = new();
    private readonly Label _hint = new();
    private readonly Button _primary = Theme.PrimaryButton("导入模组");
    private readonly Button _importMore = Theme.SecondaryButton("导入更多…");
    private readonly Button _folder = Theme.SecondaryButton("选择文件夹…");
    private readonly Button _openPack = Theme.GhostButton("打开整合包");
    private readonly Panel _empty = new();
    private readonly Panel _details = new();
    private readonly Label _detailTitle = new();
    private readonly Label _detailMeta = new();
    private readonly Label _detailDescription = new();
    private readonly CheckedListBox _campaigns = new();
    private readonly CheckedListBox _components = new();
    private readonly FlowLayoutPanel _detailActions = new();
    private readonly Label _componentsHint = new();
    private readonly Panel _officialPanel = new();
    private readonly RowStyle _officialRow = new(SizeType.Absolute, 138);
    private ModItem? _selected;
    private Action? _primaryAction;
    private bool _updatingDetails;
    private bool _syncingSelection;
    private readonly CheckBox _showMatchedSources = new();
    private string? _aliasIdentity;
    private string? _aliasCurrent;

    private enum ItemKind { Installed, Pending, Official }

    private sealed class ModItem
    {
        public ItemKind Kind { get; set; }
        public InstalledModView? Installed { get; set; }
        public SourcePackage? Package { get; set; }
        public DisplayNameResult Name { get; set; } = new();
        public string Category { get; set; } = "";
        public string Campaigns { get; set; } = "";
        public string Status { get; set; } = "";
        public string SearchText { get; set; } = "";
        public bool SourceMatches { get; set; }
    }

    public ModsPage(IShell shell)
    {
        _shell = shell;
        BackColor = Theme.Canvas;
        AllowDrop = true;
        DragEnter += OnDragEnter;
        DragDrop += OnDragDrop;
        Build();
    }

    private void Build()
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 2,
            Padding = new Padding(0)
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 63));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 37));
        var toolbarRow = new RowStyle(SizeType.Absolute, 118);
        root.RowStyles.Add(toolbarRow);
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var toolbar = Theme.CardPanel();
        toolbar.Dock = DockStyle.Fill;
        toolbar.Margin = new Padding(0, 0, 0, 8);
        toolbar.Padding = new Padding(16, 12, 16, 12);
        var title = Theme.Label("已安装与待安装", Theme.H2);
        title.Margin = new Padding(2, 0, 0, 2);
        _hint.Font = Theme.Small;
        _hint.ForeColor = Theme.Muted;
        _hint.AutoSize = true;
        _hint.Margin = new Padding(2, 0, 0, 6);
        _primary.Click += (_, _) => _primaryAction?.Invoke();
        _importMore.Click += async (_, _) => await PickFilesAsync();
        _folder.Click += async (_, _) => await PickFolderAsync();
        _openPack.Click += (_, _) => _shell.NavigateTo("sharelang");
        var buttonRow = new FlowLayoutPanel
        {
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true,
            FlowDirection = FlowDirection.LeftToRight,
            Margin = new Padding(0),
            BackColor = Color.Transparent
        };
        foreach (var b in new Control[] { _primary, _importMore, _folder, _openPack })
            b.Margin = new Padding(0, 0, 8, 0);
        buttonRow.Controls.AddRange([_primary, _importMore, _folder, _openPack]);
        Theme.StyleText(_search);
        _search.PlaceholderText = "输入中文名、英文名或文件名";
        _search.AccessibleName = "搜索模组";
        _search.Width = 240;
        _search.Margin = new Padding(0, 2, 0, 0);
        _search.TextChanged += (_, _) => FillRows();
        var searchLabel = Theme.Label("搜索", Theme.Small, Theme.Muted);
        searchLabel.Margin = new Padding(0, 0, 0, 2);
        var searchBox = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false,
            AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = new Padding(12, 0, 0, 0),
            BackColor = Color.Transparent, Anchor = AnchorStyles.Top | AnchorStyles.Right
        };
        Theme.StyleCheckBox(_showMatchedSources);
        _showMatchedSources.Text = Ui.T("显示已装好的模组文件");
        _showMatchedSources.CheckedChanged += (_, _) => FillRows();
        searchBox.Controls.AddRange([searchLabel, _search, _showMatchedSources]);
        var layout = new TableLayoutPanel
        {
            // Dock.Top (not Fill) so the auto-sized card shrinks to its content instead of
            // keeping the height it was given before DPI scaling.
            Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 2, RowCount = 3, BackColor = Color.Transparent, Margin = new Padding(0)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        layout.Controls.Add(title, 0, 0);
        layout.Controls.Add(_hint, 0, 1);
        layout.Controls.Add(buttonRow, 0, 2);
        layout.Controls.Add(searchBox, 1, 0);
        layout.SetRowSpan(searchBox, 3);
        layout.Resize += (_, _) => _hint.MaximumSize = new Size(Math.Max(200, layout.Width - searchBox.Width - 24), 0);
        toolbar.Controls.Add(layout);
        // Row height follows the content at the current DPI (AutoSize rows kept the
        // pre-scaling height and left a large empty band at 150%+).
        void FitToolbar()
        {
            if (layout.Width <= 0) return;
            var wanted = layout.GetPreferredSize(new Size(layout.Width, 0)).Height +
                         toolbar.Padding.Vertical + toolbar.Margin.Vertical + 2;
            if (Math.Abs(toolbarRow.Height - wanted) > 1) toolbarRow.Height = wanted;
        }
        layout.SizeChanged += (_, _) => FitToolbar();
        toolbar.SizeChanged += (_, _) => FitToolbar();
        VisibleChanged += (_, _) => FitToolbar();

        var listHost = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Card, Padding = new Padding(1) };
        listHost.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.Border);
            e.Graphics.DrawRectangle(pen, 0, 0, listHost.Width - 1, listHost.Height - 1);
        };
        ConfigureModsGrid();
        _empty.Dock = DockStyle.Fill;
        _empty.BackColor = Theme.Card;
        var emptyLabel = Theme.Label("拖入模组文件，或点击「导入模组」开始。", Theme.Font(12, FontStyle.Bold),
            Theme.Muted);
        emptyLabel.Anchor = AnchorStyles.None;
        emptyLabel.AutoSize = true;
        var emptyHint = Theme.Label("支持 DAZIP、旧式 .override、ZIP、7z、RAR 和已解压文件夹。",
            Theme.Small, Theme.Muted);
        emptyHint.Anchor = AnchorStyles.None;
        emptyHint.AutoSize = true;
        _empty.Controls.Add(emptyLabel);
        _empty.Controls.Add(emptyHint);
        _empty.Resize += (_, _) =>
        {
            emptyLabel.Location = new Point(Math.Max(10, (_empty.Width - emptyLabel.Width) / 2),
                Math.Max(20, _empty.Height / 2 - 22));
            emptyHint.Location = new Point(Math.Max(10, (_empty.Width - emptyHint.Width) / 2), emptyLabel.Bottom + 8);
        };
        listHost.Controls.Add(_empty);
        listHost.Controls.Add(_mods);

        _officialPanel.Dock = DockStyle.Fill;
        _officialPanel.Margin = new Padding(0, 8, 0, 8);
        _officialPanel.BackColor = Theme.Canvas;
        var officialTitle = Theme.Label("官方内容与游戏汉化（不在这里修改）", Theme.H3);
        officialTitle.Padding = new Padding(0, 0, 0, 4);
        officialTitle.Dock = DockStyle.Top;
        _official.Dock = DockStyle.Fill;
        ConfigureOfficialGrid();
        _officialPanel.Controls.Add(_official);
        _officialPanel.Controls.Add(officialTitle);

        BuildDetails();
        var left = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Padding = new Padding(0)
        };
        left.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        left.RowStyles.Add(_officialRow);
        _officialPanel.Margin = new Padding(0, 8, 0, 0);
        left.Controls.Add(listHost, 0, 0);
        left.Controls.Add(_officialPanel, 0, 1);
        _details.Margin = new Padding(10, 0, 0, 0);
        root.Controls.Add(toolbar, 0, 0);
        root.SetColumnSpan(toolbar, 2);
        root.Controls.Add(left, 0, 1);
        root.Controls.Add(_details, 1, 1);
        Controls.Add(root);
    }

    private void ConfigureModsGrid()
    {
        _mods.Dock = DockStyle.Fill;
        _mods.AutoGenerateColumns = false;
        _mods.MultiSelect = false;
        _mods.Columns.Clear();
        _mods.Columns.Add(new DataGridViewTextBoxColumn { Name = "Name", HeaderText = "模组名称", FillWeight = 36 });
        _mods.Columns.Add(new DataGridViewTextBoxColumn { Name = "Category", HeaderText = "用途", FillWeight = 24 });
        _mods.Columns.Add(new DataGridViewTextBoxColumn { Name = "Campaigns", HeaderText = "适用战役", FillWeight = 20 });
        _mods.Columns.Add(new DataGridViewTextBoxColumn { Name = "Status", HeaderText = "状态", FillWeight = 20 });
        Theme.FitColumns(_mods);
        _mods.CellFormatting += (_, e) =>
        {
            if (e.RowIndex >= 0 && e.ColumnIndex >= 0)
                _mods.Rows[e.RowIndex].Cells[e.ColumnIndex].ToolTipText =
                    Convert.ToString(e.Value) ?? "";
        };
        _mods.SelectionChanged += (_, _) =>
        {
            if (_syncingSelection) return;
            if (_mods.SelectedRows.Count > 0) _official.ClearSelection();
            ShowSelected();
        };
        _mods.AllowDrop = true;
        _mods.DragEnter += OnDragEnter;
        _mods.DragDrop += OnDragDrop;
        _empty.Visible = true;
    }

    private void ConfigureOfficialGrid()
    {
        _official.AutoGenerateColumns = false;
        _official.MultiSelect = false;
        _official.Columns.Clear();
        _official.Columns.Add(new DataGridViewTextBoxColumn { Name = "Name", HeaderText = "名称", FillWeight = 34 });
        _official.Columns.Add(new DataGridViewTextBoxColumn { Name = "Detail", HeaderText = "类别", FillWeight = 30 });
        _official.Columns.Add(new DataGridViewTextBoxColumn { Name = "Managed", HeaderText = "由谁管理", FillWeight = 36 });
        Theme.FitColumns(_official);
        _official.CellFormatting += (_, e) =>
        {
            if (e.RowIndex >= 0 && e.ColumnIndex >= 0)
                _official.Rows[e.RowIndex].Cells[e.ColumnIndex].ToolTipText =
                    Convert.ToString(e.Value) ?? "";
        };
        _official.SelectionChanged += (_, _) =>
        {
            if (_syncingSelection) return;
            if (_official.SelectedRows.Count > 0) _mods.ClearSelection();
            ShowSelected();
        };
    }

    private void BuildDetails()
    {
        _details.Dock = DockStyle.Fill;
        _details.BackColor = Theme.Card;
        _details.Padding = new Padding(0);
        _details.AutoScroll = false;
        var scroll = new Panel
        {
            Dock = DockStyle.Fill,
            AutoScroll = true,
            BackColor = Theme.Card,
            Padding = new Padding(18, 14, 18, 8)
        };
        var title = Theme.Label("详情", Theme.H3);
        title.Dock = DockStyle.Top;
        _detailTitle.Font = Theme.H3;
        _detailTitle.AutoSize = false;
        _detailTitle.Height = 26;
        _detailTitle.AutoEllipsis = true;
        _detailTitle.Dock = DockStyle.Top;
        _detailMeta.Font = Theme.Small;
        _detailMeta.ForeColor = Theme.Muted;
        _detailMeta.AutoSize = false;
        _detailMeta.Height = 70;
        _detailMeta.AutoEllipsis = false;
        _detailMeta.Dock = DockStyle.Top;
        _detailMeta.Padding = new Padding(0, 3, 0, 4);
        _detailDescription.Font = Theme.Small;
        _detailDescription.ForeColor = Theme.Muted;
        _detailDescription.AutoSize = false;
        _detailDescription.Height = 64;
        _detailDescription.Dock = DockStyle.Top;
        _componentsHint.Font = Theme.Small;
        _componentsHint.ForeColor = Theme.Muted;
        _componentsHint.AutoSize = false;
        _componentsHint.Height = 58;
        _componentsHint.Dock = DockStyle.Top;
        _components.Dock = DockStyle.Top;
        _components.Height = 86;
        _components.Font = Theme.Body;
        _components.BorderStyle = BorderStyle.FixedSingle;
        _components.CheckOnClick = true;
        _components.ItemCheck += (_, e) => SyncComponents(e);
        _campaigns.Dock = DockStyle.Top;
        _campaigns.Height = 76;
        _campaigns.Font = Theme.Body;
        _campaigns.BorderStyle = BorderStyle.FixedSingle;
        _campaigns.CheckOnClick = true;
        _detailActions.Dock = DockStyle.Bottom;
        _detailActions.AutoSize = true;
        _detailActions.WrapContents = true;
        _detailActions.Padding = new Padding(18, 4, 18, 8);
        scroll.Controls.Add(_campaigns);
        scroll.Controls.Add(_components);
        scroll.Controls.Add(_componentsHint);
        scroll.Controls.Add(_detailDescription);
        scroll.Controls.Add(_detailMeta);
        scroll.Controls.Add(_detailTitle);
        scroll.Controls.Add(title);
        _details.Controls.Add(scroll);
        _details.Controls.Add(_detailActions);
    }

    public void RefreshView()
    {
        _syncingSelection = true;
        FillRows();
        FillOfficials();
        _syncingSelection = false;
        _official.ClearSelection();
        if (_mods.Rows.Count > 0)
        {
            _mods.ClearSelection();
            _mods.Rows[0].Selected = true;
            _selected = _mods.Rows[0].Tag as ModItem;
        }
        else _selected = null;
        UpdatePrimary();
        if (_selected is null) ShowHintOnly();
        else ShowSelected();
        // Keep the placeholder visible: an auto-focused empty TextBox hides it.
        if (_search.Focused && _search.TextLength == 0) ActiveControl = _mods;
    }

    private void FillRows()
    {
        var host = _shell.Host;
        var inv = host.Inventory;
        var names = host.DisplayNames;
        var filter = _search.Text.Trim();
        var previousId = _selected?.Name.Uid + "|" + _selected?.Name.ComponentId + "|" +
                         _selected?.Installed?.ModId + "|" + _selected?.Package?.SourceId;
        _mods.Rows.Clear();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var items = new List<ModItem>();

        if (inv is not null)
        {
            var registeredComponents = inv.Mods.Where(m => !m.IsOfficial && !m.FilesMissing)
                .SelectMany(m => m.AddInKeys).Select(k => "dazip-" + SourceInspector.SanitizeId(k.Uid))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var mod in inv.Mods.Where(m => !m.IsOfficial))
            {
                // A registered DAZIP row already represents the same installed mod.
                if (mod.AddInKeys.Count == 0 && mod.Managed && registeredComponents.Contains(mod.DisplayName)) continue;
                var uid = mod.AddInKeys.FirstOrDefault()?.Uid;
                var key = string.IsNullOrWhiteSpace(uid) ? mod.ModId : "uid:" + uid;
                if (!seen.Add(key)) continue;
                // A DAZIP installed by the manager shows up twice: as its AddIn registration and
                // as the files the manager owns ("dazip-<uid>"). Show the AddIn row only.
                if (IsDuplicateManagedDazip(mod, inv)) continue;
                var name = ResolveInstalledName(mod, names);
                // Game translations are protected content, not mods; they are listed with
                // official content so a new player does not disable or delete them here.
                if (IsLanguageContent(mod, name)) continue;
                var campaignText = mod.AddInKeys.Count > 0
                    ? CampaignText(mod.AddInKeys, names)
                    : CampaignFromPaths(mod.RelativePaths);
                var category = name.Note ?? FriendlyKind(mod);
                var search = name.SearchHaystack + " " + mod.Status + " " + category + " " +
                             string.Join(" ", mod.RelativePaths.Take(6));
                items.Add(new ModItem
                {
                    Kind = ItemKind.Installed, Installed = mod, Name = name,
                    Category = category, Campaigns = campaignText,
                    Status = host.MissingFileCount(mod) switch { > 0 => "未完整安装", < 0 => "无法核验", _ => mod.ChangedCount > 0 ? "文件已变更" : ShortStatus(mod) },
                    SearchText = search
                });
            }
        }
        // 已经通过管理器装好的组件：其原包不再作为“待安装”重复出现（勾“显示已装好的模组文件”仍可看到）。
        var installedComponents = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (inv is not null)
        {
            foreach (var m in inv.Mods.Where(m => m.Managed && !m.FilesMissing))
            {
                if (m.ModId.StartsWith("managed-", StringComparison.OrdinalIgnoreCase))
                    installedComponents.Add(m.ModId["managed-".Length..]);
                foreach (var k in m.AddInKeys) installedComponents.Add("dazip-" + SourceInspector.SanitizeId(k.Uid));
            }
            foreach (var f in inv.Files.Where(f => f.IsManaged))
                foreach (var c in f.OwnedComponentIds) installedComponents.Add(c);
        }
        var scannedFiles = inv?.Files.ToLookup(f => $"{f.Root}/{f.RelativePath}", StringComparer.OrdinalIgnoreCase);
        var scannedAddIns = inv?.AddIns.ToLookup(a => a.Key);
        foreach (var package in host.Packages)
        {
            var matches = package.Blockers.Count == 0 && package.Components.Count > 0 &&
                scannedFiles is not null && scannedAddIns is not null && package.Components.All(c =>
                    c.Files.Count > 0 && c.Files.All(f => !string.IsNullOrEmpty(f.Sha256) &&
                        scannedFiles[$"{f.Root}/{f.RelativeTarget}"].Any(onDisk =>
                            string.Equals(onDisk.Sha256, f.Sha256, StringComparison.OrdinalIgnoreCase))) &&
                    c.AddIns.All(a => scannedAddIns[a.Key].Select(r => r.Enabled).SequenceEqual([a.Enabled])));
            matches |= package.Blockers.Count == 0 &&
                       package.Components.Any(c => installedComponents.Contains(c.ComponentId));
            if (matches && !_showMatchedSources.Checked) continue;
            var name = package.Components.Count == 1
                ? ResolvePendingComponent(package.Components[0], package, names)
                : names.ResolveComponent("", "", package.DisplayName);
            var registrations = package.Components.SelectMany(c => c.AddIns).Select(r => r.Key)
                .OrderBy(k => k.ExtendedModuleUid == "Single Player" ? 0 : 1).ToList();
            var campaigns = registrations.Count > 0 ? CampaignText(registrations, names) :
                string.Join(" / ", package.Components.Select(c => CampaignText(c.Scope))
                    .Where(x => x.Length > 0).Distinct());
            var componentNames = string.Join(" ", package.Components.Select(c => c.DisplayName));
            var search = $"{name.SearchHaystack} {package.DisplayName} {package.SourcePath} {package.SourceSha256} {componentNames}";
            items.Add(new ModItem
            {
                Kind = ItemKind.Pending, Package = package, Name = name,
                Category = "待安装", Campaigns = campaigns.Length == 0 ? "—" : campaigns,
                Status = package.Blockers.Count > 0 ? "待确认" : matches ? "已匹配" : "待预览",
                SourceMatches = matches,
                SearchText = search
            });
        }

        foreach (var item in items)
        {
            if (filter.Length > 0 && !item.SearchText.Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;
            var index = _mods.Rows.Add(Ui.ModName(item.Name), Ui.Translate(item.Category),
                Ui.Translate(item.Campaigns), Ui.Translate(item.Status));
            _mods.Rows[index].Tag = item;
            if (item.Kind == ItemKind.Pending)
                _mods.Rows[index].DefaultCellStyle.ForeColor = Theme.AccentDark;
            else if (item.Status.Contains("缺失", StringComparison.OrdinalIgnoreCase) || item.Status == "未完整安装")
                _mods.Rows[index].DefaultCellStyle.ForeColor = Theme.Danger;
        }
        _empty.Visible = _mods.Rows.Count == 0;
        _empty.BringToFront();

        if (_mods.Rows.Count > 0)
        {
            var index = 0;
            if (previousId is not null)
            {
                for (var i = 0; i < _mods.Rows.Count; i++)
                {
                    var item = _mods.Rows[i].Tag as ModItem;
                    var id = item?.Name.Uid + "|" + item?.Name.ComponentId + "|" +
                             item?.Installed?.ModId + "|" + item?.Package?.SourceId;
                    if (id == previousId) { index = i; break; }
                }
            }
            _mods.Rows[index].Selected = true;
            _selected = _mods.Rows[index].Tag as ModItem;
        }
        else _selected = null;
    }

    private void FillOfficials()
    {
        var inv = _shell.Host.Inventory;
        _official.Rows.Clear();
        var names = _shell.Host.DisplayNames;
        var filter = _search.Text.Trim();
        if (inv is not null)
        {
            foreach (var group in inv.Mods.Where(m => m.IsOfficial)
                         .GroupBy(m => m.AddInKeys.FirstOrDefault()?.Uid ?? m.DisplayName,
                             StringComparer.OrdinalIgnoreCase))
            {
                var mod = group.First();
                var uid = mod.AddInKeys.FirstOrDefault()?.Uid ?? "";
                var name = names.ResolveAddIn(uid, mod.DisplayName);
                var hay = name.SearchHaystack + " 官方 Steam";
                if (filter.Length > 0 && !hay.Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;
                var row = _official.Rows.Add(Ui.ModName(name),
                    Ui.Translate(name.Note ?? "官方内容"), Ui.T("Steam 自带"));
                _official.Rows[row].Tag = new ModItem
                {
                    Kind = ItemKind.Official, Installed = mod, Name = name,
                    Category = "官方内容", Campaigns = "—", Status = "由 Steam 管理", SearchText = hay
                };
            }
        }
        if (inv is not null)
        {
            foreach (var mod in inv.Mods.Where(m => !m.IsOfficial))
            {
                var name = ResolveInstalledName(mod, names);
                if (!IsLanguageContent(mod, name)) continue;
                var hay = name.SearchHaystack + " 汉化 语言 " + mod.DisplayName;
                if (filter.Length > 0 && !hay.Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;
                var row = _official.Rows.Add(Ui.ModName(name), Ui.T("游戏汉化"),
                    Ui.T("受保护，在整合包页切换"));
                _official.Rows[row].Tag = new ModItem
                {
                    Kind = ItemKind.Official, Installed = mod, Name = name,
                    Category = "游戏汉化", Campaigns = "—", Status = "受保护", SearchText = hay
                };
            }
        }
        _officialPanel.Visible = _official.Rows.Count > 0;
        // Height follows the row count so two official items are not squeezed into a
        // separate scrolling box (was a fixed 138 px).
        var rows = Math.Min(_official.Rows.Count, 4);
        _officialRow.Height = rows == 0 ? 0
            : LogicalToDeviceUnits(34) + _official.ColumnHeadersHeight + rows * _official.RowTemplate.Height + 6;
    }

    private void UpdatePrimary()
    {
        var host = _shell.Host;
        var canPlan = host.Inventory is not null && host.Packages.Count > 0 &&
                      host.SelectedComponents.Count > 0;
        if (canPlan)
        {
            _primary.Text = "生成安装预览";
            _primaryAction = BuildPlanAndPreview;
            _importMore.Visible = true;
            _hint.Text = $"{host.Packages.Count} 个模组文件，已选 {host.SelectedComponents.Count} 项；安装前会先列出要改动的文件。";
        }
        else
        {
            _primary.Text = "导入模组";
            _primaryAction = async () => await PickFilesAsync();
            _importMore.Visible = false;
            _hint.Text = host.Inventory is null
                ? "请先在首页完成游戏检查，再导入模组。"
                : host.Packages.Count == 0
                    ? "拖入文件或文件夹；支持 DAZIP、旧式 override、ZIP、7z、RAR 和已解压文件夹。"
                    : "模组文件已导入；请在下方至少勾选一项。";
        }
        _primary.Enabled = _primaryAction is not null;
        Ui.ApplyTo(this);
    }

    private void ShowSelected()
    {
        if (_updatingDetails) return;
        ModItem? item = null;
        if (_official.SelectedRows.Count > 0) item = _official.SelectedRows[0].Tag as ModItem;
        else if (_mods.SelectedRows.Count > 0) item = _mods.SelectedRows[0].Tag as ModItem;
        if (item is null)
        {
            ShowHintOnly();
            return;
        }
        _selected = item;
        _updatingDetails = true;
        try
        {
            _detailTitle.Text = Ui.ModName(item.Name);
            _detailMeta.Text = BuildMeta(item);
            // The name table's description already says how to use the mod; only fall back
            // to the built-in tip when there is none (avoids saying the same thing twice).
            var usage = item.Kind == ItemKind.Installed && item.Name.Description is null
                ? Ui.Translate(UsageTip(item.Installed?.AddInKeys.FirstOrDefault()?.Uid ?? ""))
                : "";
            var note = Ui.Translate(item.Name.Description ?? item.Name.Note ??
                (item.Kind == ItemKind.Pending
                    ? Ui.T("文件已读入，生成预览时会核对已有文件。")
                    : item.Installed?.Manual == true && item.Installed.AddInKeys.Count == 0
                        ? Ui.T("这是手动复制进 override 文件夹的模组，管理器只读识别，不会改动它。要删除请到「打开所在文件夹」里手动处理。")
                        : Ui.T("名称表里还没有这个模组的说明。")));
            var basis = item.Name.Confidence switch
            {
                "by-name" => "\n" + Ui.T("识别依据：只按名称匹配，未核对文件哈希；如果不对，可以设置本地别名。"),
                "verified-folder" => "\n" + Ui.T("识别依据：文件夹名与作者说明一致。"),
                _ => ""
            };
            var missing = item.Installed is null ? 0 : _shell.Host.MissingFileCount(item.Installed);
            var incomplete = missing switch
            {
                < 0 => Ui.T("无法核验，请检查原包及文件访问权限。") + "\n",
                > 0 => Ui.F("缺少 {0} 个文件。请核对原包和冲突选择，先备份再修复。", missing) + "\n",
                _ => ""
            };
            if (item.Installed?.ChangedCount > 0)
                incomplete += Ui.F("{0} 个文件与安装时不同，可能包含个人配置，请勿直接覆盖。", item.Installed.ChangedCount) + "\n";
            _detailDescription.Text = incomplete + note + (usage.Length == 0 ? "" : "\n" + usage) + basis;
            _components.Items.Clear();
            _campaigns.Items.Clear();
            _components.Visible = item.Kind == ItemKind.Pending;
            _campaigns.Visible = item.Kind == ItemKind.Installed && item.Installed?.AddInKeys.Count > 0;
            _componentsHint.Visible = _components.Visible || _campaigns.Visible;
            _componentsHint.Text = item.Kind == ItemKind.Pending
                ? item.SourceMatches ? Ui.T("这个模组已经装好，不用再装。")
                    : Ui.T("勾选要安装的内容。")
                : _campaigns.Visible ? "勾选战役后，点下面的启用或停用；不会删除文件。" : "";
            _aliasIdentity = null;
            _aliasCurrent = null;
            if (item.Kind == ItemKind.Pending && item.Package is not null)
            {
                foreach (var component in item.Package.Components)
                {
                    var componentName = ResolvePendingComponent(component, item.Package, _shell.Host.DisplayNames);
                    var idx = _components.Items.Add(Ui.ModName(componentName) + (component.Optional ? Ui.T("（可选）") : ""));
                    _components.SetItemChecked(idx, _shell.Host.SelectedComponents.Contains(component.ComponentId));
                }
                _aliasIdentity = "component:" + (item.Package.Components.FirstOrDefault()?.ComponentId ?? "");
                _aliasCurrent = _shell.Host.DisplayNames.GetAlias(_aliasIdentity);
            }
            else if (item.Kind == ItemKind.Installed && item.Installed is not null &&
                     item.Installed.AddInKeys.Count > 0)
            {
                foreach (var key in item.Installed.AddInKeys)
                    _campaigns.Items.Add(new CampaignItem(key));
                var uid = item.Installed.AddInKeys[0].Uid;
                _aliasIdentity = "addin:" + uid;
                _aliasCurrent = _shell.Host.DisplayNames.GetAlias(_aliasIdentity);
            }
            _detailActions.Controls.Clear();
            if (item.Kind == ItemKind.Installed && item.Installed is not null)
            {
                if (item.Installed.AddInKeys.Count > 0)
                {
                    _detailActions.Controls.Add(Theme.SecondaryButton("启用所选战役",
                        async (_, _) => await ToggleCampaignsAsync(true)));
                    _detailActions.Controls.Add(Theme.SecondaryButton("停用所选战役",
                        async (_, _) => await ToggleCampaignsAsync(false)));
                    _detailActions.Controls.Add(Theme.GhostButton("设置本地别名…", (_, _) => SetAlias()));
                    if (item.Installed.AddInKeys.Any(k =>
                            k.Uid.Equals("FTG_UIMOD", StringComparison.OrdinalIgnoreCase)))
                        _detailActions.Controls.Add(Theme.SecondaryButton("调整游戏字号…",
                            (_, _) => new FtgConfiguratorDialog(_shell.Host).ShowDialog(this)));
                }
                if (item.Installed.AddInKeys.Count == 0)
                {
                    _aliasIdentity ??= "override:" + item.Installed.DisplayName;
                    _aliasCurrent ??= _shell.Host.DisplayNames.GetAlias(_aliasIdentity);
                    _detailActions.Controls.Add(Theme.SecondaryButton("打开所在文件夹",
                        (_, _) => OpenModFolder(item.Installed)));
                    _detailActions.Controls.Add(Theme.GhostButton("设置本地别名…", (_, _) => SetAlias()));
                }
                AddSourceButton(item);
                _detailActions.Controls.Add(Theme.GhostButton("查看历史与撤销",
                    (_, _) => _shell.NavigateTo("history")));
            }
            else if (item.Kind == ItemKind.Pending && item.Package is not null)
            {
                _detailActions.Controls.Add(Theme.PrimaryButton("生成安装预览",
                    (_, _) => BuildPlanAndPreview()));
                _detailActions.Controls.Add(Theme.GhostButton("设置组件别名…", (_, _) => SetAlias()));
                _detailActions.Controls.Add(Theme.GhostButton("移除导入",
                    (_, _) =>
                    {
                        _shell.Host.RemovePackage(item.Package.SourceId);
                        RefreshView();
                    }));
            }
            else if (item.Kind == ItemKind.Official)
            {
                if (item.Name.IsLanguage)
                    _detailActions.Controls.Add(Theme.SecondaryButton("去切换游戏语言",
                        (_, _) => _shell.NavigateTo("sharelang")));
            }
        }
        finally { _updatingDetails = false; }
        Ui.ApplyTo(this);
    }

    private string BuildMeta(ModItem item)
    {
        var name = item.Name;
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(name.OriginalName) &&
            !name.OriginalName.Equals(name.DisplayName, StringComparison.OrdinalIgnoreCase))
            parts.Add(Ui.T("原名：") + name.OriginalName);
        if (!string.IsNullOrWhiteSpace(name.EnglishName)) parts.Add(Ui.T("英文：") + name.EnglishName);
        if (!string.IsNullOrWhiteSpace(name.Uid)) parts.Add(Ui.T("UID：") + name.Uid);
        if (!string.IsNullOrWhiteSpace(name.ComponentId)) parts.Add(Ui.T("组件：") + name.ComponentId);
        if (!string.IsNullOrWhiteSpace(item.Package?.SourceSha256))
            parts.Add("SHA-256：" + item.Package.SourceSha256[..16] + "…");
        if (!string.IsNullOrWhiteSpace(item.Package?.SourcePath))
            parts.Add(Ui.T("文件：") + Path.GetFileName(item.Package.SourcePath));
        if (item.Installed?.IsOfficial == true) parts.Add(Ui.T("由 Steam 管理，不计入玩家模组"));
        if (item.Installed is { AddInKeys.Count: 0 } manual && manual.Manual)
            parts.Add(Ui.T("文件夹：") + manual.DisplayName + "  ·  " + Ui.F("{0} 个文件", manual.RelativePaths.Count));
        return string.Join("   ·   ", parts);
    }

    private static string UsageTip(string uid) => uid.ToUpperInvariant() switch
    {
        "WRK_RESPEC_MOD" => "进游戏怎么用：按作者说明在营地/角色处使用洗点乌鸦；只影响当前存档。",
        "BF_MAGIC_LOCKS" => "进游戏怎么用：对锁施放开锁魔法；以“适用战役”中启用的条目为准。",
        "MER_STORAGE" => "进游戏怎么用：进入营地后使用新增储物箱；存档前确认物品已放入。",
        "FTG_UIMOD" => "进游戏怎么用：用上方“调整游戏字号…”打开你确认的配置器；推荐 NPC 字幕和玩家选项都用 16。",
        _ when uid.Contains("TACTIC", StringComparison.OrdinalIgnoreCase) =>
            "进游戏怎么用：在战术界面查看新增槽位；兼容性以作者说明为准。",
        _ => ""
    };

    private static DisplayNameResult ResolveInstalledName(InstalledModView mod, DisplayNameService names)
    {
        var uid = mod.AddInKeys.FirstOrDefault()?.Uid;
        if (!string.IsNullOrWhiteSpace(uid))
            return names.ResolveAddIn(uid!, mod.DisplayName, mod.AddInKeys.FirstOrDefault()?.Display,
                mod.RelativePaths.FirstOrDefault());
        if (mod.Managed && mod.ModId.StartsWith("managed-", StringComparison.OrdinalIgnoreCase))
            return names.ResolveComponent(mod.DisplayName, "", mod.DisplayName);
        if (mod.Manual) return names.ResolveOverrideFolder(mod.DisplayName);
        return names.ResolveAddIn("", mod.DisplayName, null, mod.RelativePaths.FirstOrDefault());
    }

    internal static bool IsDuplicateManagedDazip(InstalledModView mod, InventorySnapshot inv) =>
        mod.Managed && mod.AddInKeys.Count == 0 &&
        mod.ModId.StartsWith("managed-dazip-", StringComparison.OrdinalIgnoreCase) &&
        inv.Mods.Any(m => m.AddInKeys.Any(k =>
            string.Equals("dazip-" + k.Uid, mod.DisplayName, StringComparison.OrdinalIgnoreCase)));

    private static bool IsLanguageContent(InstalledModView mod, DisplayNameResult name)
    {
        if (name.IsLanguage) return true;
        if (mod.AddInKeys.Count > 0 || mod.RelativePaths.Count == 0) return false;
        // A manual folder that only contains game-text resources (.tlk/.gfx) is a translation.
        return mod.RelativePaths.All(p =>
            p.EndsWith(".tlk", StringComparison.OrdinalIgnoreCase) ||
            p.EndsWith(".gfx", StringComparison.OrdinalIgnoreCase) ||
            p.EndsWith(".txt", StringComparison.OrdinalIgnoreCase));
    }

    private static string FriendlyKind(InstalledModView mod) => mod.Kind switch
    {
        "手工 override" => "手动安装的文件",
        "管理器部署" => "由管理器安装",
        "AddIn 注册" => "模组",
        _ => mod.Kind
    };

    /// <summary>Short status words; the long explanation lives in the details pane.</summary>
    private static string ShortStatus(InstalledModView mod)
    {
        if (mod.FilesMissing) return "文件缺失";
        if (mod.AddInKeys.Count > 0) return mod.Enabled ? "已启用" : "已停用";
        if (mod.Status.Contains("已保护", StringComparison.Ordinal)) return "受保护";
        if (mod.Managed) return "已安装";
        return mod.Manual ? "手动安装" : mod.Status;
    }

    private static string CampaignFromPaths(IReadOnlyCollection<string> paths)
    {
        if (paths.Count == 0) return "—";
        var ep1 = paths.Any(p => p.Contains("core_ep1/", StringComparison.OrdinalIgnoreCase) ||
                                 p.Contains("DAO_PRC_EP_1", StringComparison.OrdinalIgnoreCase));
        var core = paths.Any(p => p.StartsWith("packages/core/", StringComparison.OrdinalIgnoreCase));
        return ep1 && !core ? Ui.T("觉醒") : Ui.T("通用");
    }

    private void OpenModFolder(InstalledModView mod)
    {
        var profile = _shell.Host.Profile;
        var first = mod.RelativePaths.FirstOrDefault();
        if (profile is null || first is null) return;
        try
        {
            var full = Path.GetFullPath(Path.Combine(profile.UserRoot, first.Replace('/', Path.DirectorySeparatorChar)));
            var dir = Path.GetDirectoryName(full);
            // Walk up to the top folder under override so the player sees the whole mod.
            var overrideRoot = Path.GetFullPath(Path.Combine(profile.UserRoot, "packages", "core", "override"));
            while (dir is not null && Path.GetDirectoryName(dir) is { } parent &&
                   !string.Equals(parent, overrideRoot, StringComparison.OrdinalIgnoreCase) &&
                   parent.StartsWith(overrideRoot, StringComparison.OrdinalIgnoreCase))
                dir = parent;
            if (dir is null || !dir.StartsWith(Path.GetFullPath(profile.UserRoot), StringComparison.OrdinalIgnoreCase) ||
                !Directory.Exists(dir)) return;
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe")
            {
                ArgumentList = { dir }, UseShellExecute = false
            });
        }
        catch (Exception ex) { Theme.ShowError(this, ex.Message, "打不开文件夹"); }
    }

    private void AddSourceButton(ModItem item)
    {
        var url = item.Name.Source;
        // Only https links that ship inside the embedded name table are opened.
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            uri.Scheme != Uri.UriSchemeHttps) return;
        _detailActions.Controls.Add(Theme.GhostButton("打开模组发布页", (_, _) =>
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uri.AbsoluteUri)
                { UseShellExecute = true });
            }
            catch (Exception ex) { Theme.ShowError(this, ex.Message, "打不开网页"); }
        }));
    }

    private static DisplayNameResult ResolvePendingComponent(ComponentDefinition component, SourcePackage package,
        DisplayNameService names)
    {
        var fileName = Path.GetFileName(package.SourcePath);
        var resolved = names.ResolveComponent(component.ComponentId, component.RecipeId,
            component.DisplayName, component.SourceId, package.DisplayName, fileName);
        var registration = component.AddIns.FirstOrDefault();
        if (registration is null || resolved.IsAlias || resolved.CatalogName is not null) return resolved;
        return names.ResolveAddIn(registration.Key.Uid, component.DisplayName, package.DisplayName, fileName);
    }

    private void SyncComponents(ItemCheckEventArgs e)
    {
        if (_updatingDetails || _selected?.Package is null) return;
        if (e.Index < 0 || e.Index >= _selected.Package.Components.Count) return;
        var component = _selected.Package.Components[e.Index];
        if (e.NewValue == CheckState.Checked) _shell.Host.SelectedComponents.Add(component.ComponentId);
        else _shell.Host.SelectedComponents.Remove(component.ComponentId);
        _shell.Host.SelectionExplicit = true;
        _shell.Host.SaveProfileState();
        UpdatePrimary();
        ShowSelectedHintForComponents();
    }

    private void ShowSelectedHintForComponents()
    {
        _hint.Text = _shell.Host.SelectedComponents.Count == 0
            ? "当前没有勾选组件；生成预览不会写入任何文件。"
            : $"已选 {_shell.Host.SelectedComponents.Count} 个组件；可以生成安装预览。";
    }

    private void ShowHintOnly()
    {
        _detailTitle.Text = "选中一项查看细节";
        _detailMeta.Text = "";
        _detailDescription.Text = "已安装和待安装的模组会出现在这里。";
        _components.Items.Clear();
        _campaigns.Items.Clear();
        _components.Visible = false;
        _campaigns.Visible = false;
        _componentsHint.Visible = false;
        _detailActions.Controls.Clear();
        _aliasIdentity = null;
        Ui.ApplyTo(this);
    }

    private static string CampaignText(IEnumerable<AddInKey> keys, DisplayNameService names)
    {
        var list = keys.Select(k => CampaignText(k.ExtendedModuleUid, names))
            .Where(x => x.Length > 0).Distinct().ToList();
        // Five registrations (e.g. Magic Locks) are summarised; details list each one.
        return list.Count <= 2 ? string.Join(" / ", list) : Ui.F("{0}等 {1} 个", list[0], list.Count);
    }

    private static string CampaignText(string campaign, DisplayNameService? names = null) =>
        campaign switch
        {
            "" => Ui.T("未指定战役"),
            "Single Player" => Ui.T("本篇"),
            "DAO_PRC_EP_1" => Ui.T("觉醒"),
            "core" => Ui.T("通用"),
            _ => Ui.Translate(names?.ResolveAddIn(campaign, campaign).DisplayName ?? campaign)
        };

    private static string CampaignText(ComponentScope scope) => scope switch
    {
        ComponentScope.SinglePlayer => Ui.T("本篇"),
        ComponentScope.Awakening => Ui.T("觉醒"),
        ComponentScope.Language => Ui.T("语言"),
        ComponentScope.Core => Ui.T("通用"),
        ComponentScope.Dafix => "DAFix",
        _ => ""
    };

    private sealed class CampaignItem
    {
        public AddInKey Key { get; }
        public CampaignItem(AddInKey key) => Key = key;
        public override string ToString() =>
            $"{CampaignTextText(Key.ExtendedModuleUid)}  ({Key.Uid})";
        private static string CampaignTextText(string campaign) => campaign switch
        {
            "" => Ui.T("空战役键"),
            "Single Player" => Ui.T("本篇"),
            "DAO_PRC_EP_1" => Ui.T("觉醒"),
            _ => campaign
        };
    }

    private async Task ToggleCampaignsAsync(bool enable)
    {
        if (_selected?.Installed is null || _shell.Host.Inventory is null || _shell.Host.Profile is null)
            return;
        var keys = _campaigns.CheckedItems.Cast<CampaignItem>().Select(c => c.Key).ToList();
        if (keys.Count == 0)
        {
            Theme.ShowError(this, "请先勾选至少一个战役注册。");
            return;
        }
        var plan = new AddInToggleService().BuildTogglePlan(_shell.Host.Profile,
            _shell.Host.Inventory, keys, enable);
        _shell.Host.SetPlan(plan);
        _shell.NavigateTo("preview");
        await Task.CompletedTask;
    }

    private void SetAlias()
    {
        if (_aliasIdentity is null) return;
        using var dialog = new PromptDialog("本地显示别名",
            "只改变列表和详情里的显示名；不会改 UID、战役键、路径或哈希。留空恢复名称表。",
            _aliasCurrent ?? "");
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        _shell.Host.DisplayNames.SetAlias(_aliasIdentity, dialog.Value);
        RefreshView();
        _shell.Toast("本地别名已保存。");
    }

    private void BuildPlanAndPreview()
    {
        try
        {
            if (_shell.Host.Inventory is null)
                throw new InvalidOperationException("请先在首页完成游戏检查。");
            if (_shell.Host.Packages.Count == 0)
                throw new InvalidOperationException("请先导入模组文件。");
            if (_shell.Host.SelectedComponents.Count == 0)
                throw new InvalidOperationException("请在右侧至少勾选一项。");
            _shell.Host.BuildPlan();
            _shell.NavigateTo("preview");
        }
        catch (Exception ex)
        {
            Theme.ShowError(this, ex.Message, "不能生成预览");
        }
    }

    private async Task PickFilesAsync()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "选择模组原包",
            Multiselect = true,
            Filter = "DAO 模组包 (*.dazip;*.override;*.zip;*.7z;*.rar)|*.dazip;*.override;*.zip;*.7z;*.rar|所有文件 (*.*)|*.*"
        };
        if (dialog.ShowDialog(this) == DialogResult.OK) await ImportAsync(dialog.FileNames);
    }

    private async Task PickFolderAsync()
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "选择已解压模组文件夹（不要选择整合包）",
            UseDescriptionForTitle = true
        };
        if (dialog.ShowDialog(this) == DialogResult.OK) await ImportAsync([dialog.SelectedPath]);
    }

    private async Task ImportAsync(IEnumerable<string> paths)
    {
        try
        {
            var list = paths.ToList();
            await _shell.RunBusyAsync("正在检查模组文件…", async (progress, ct) =>
            {
                var (added, errors) = await _shell.Host.ImportPathsAsync(list, progress, ct);
                if (added.Count == 0 && errors.Count > 0)
                    throw new InvalidOperationException(string.Join("\n", errors));
                if (errors.Count > 0) _shell.Toast(string.Join("；", errors));
                else _shell.Toast($"已导入 {added.Count} 个原包。");
            });
            RefreshView();
        }
        catch (Exception ex)
        {
            Theme.ShowError(this, ex.Message, "导入失败");
        }
    }

    private void OnDragEnter(object? sender, DragEventArgs e)
    {
        if (e.Data?.GetDataPresent(DataFormats.FileDrop) == true)
            e.Effect = DragDropEffects.Copy;
    }

    private async void OnDragDrop(object? sender, DragEventArgs e)
    {
        if (e.Data?.GetData(DataFormats.FileDrop) is string[] paths)
            await ImportAsync(paths);
    }
}
