using DaoModManager.Core.Language;
using DaoModManager.Core.Models;
using DaoModManager.Core.Sharing;
using DaoModManager.Core.Util;

namespace DaoModManager.App;

public sealed class ShareLanguagePage : UserControl, IPage
{
    private readonly IShell _shell;
    private readonly TabControl _tabs = new();
    private readonly Label _packStatus = new();
    private readonly Label _gameReady = new();
    private readonly Label _previewSummary = new();
    private readonly Button _previewButton = Theme.PrimaryButton("查看安装预览 →");
    private readonly DataGridView _missingGrid = Theme.Grid();
    private readonly CheckedListBox _packComponents = new();
    private readonly ComboBox _packLanguage = new();
    private readonly ComboBox _language = new();
    private readonly Label _currentLanguage = new();
    private readonly Label _languageSource = new();
    private readonly Label _languageMessage = new();
    private readonly TextBox _exportDir = new();
    private readonly ComboBox _exportDistribution = new();
    private readonly DataGridView _licenseGrid = Theme.Grid();
    private bool _fillingLicenses;
    private readonly TextBox _erfPath = new();
    private readonly TextBox _gfxPath = new();
    private readonly TextBox _ttfPath = new();
    private readonly TextBox _builderPath = new();
    private readonly TextBox _pythonPath = new();
    private readonly Label _builderHash = new();
    private readonly Label _hybridStatus = new();
    private readonly CheckBox _builderConfirmed = new();
    private string? _packRoot;
    private bool _suppressPackLanguageEvent;
    private bool _pendingPackAutoTried;
    private Panel? _missingCard;
    private Panel? _exportCard;

    public ShareLanguagePage(IShell shell)
    {
        _shell = shell;
        BackColor = Theme.Canvas;
        Build();
    }

    private void Build()
    {
        _tabs.Dock = DockStyle.Fill;
        _tabs.Font = Theme.Body;
        _tabs.Appearance = TabAppearance.Normal;
        var shareTab = new TabPage("整合包")
        {
            BackColor = Theme.Canvas, Padding = new Padding(14, 14, 14, 14), AutoScroll = true
        };
        var languageTab = new TabPage("语言与高级")
        {
            BackColor = Theme.Canvas, Padding = new Padding(14, 14, 14, 14), AutoScroll = true
        };
        BuildShare(shareTab);
        BuildLanguage(languageTab);
        _tabs.TabPages.Add(shareTab);
        _tabs.TabPages.Add(languageTab);
        Controls.Add(_tabs);
        _tabs.SelectedIndexChanged += (_, _) => RefreshView();
    }

    private void BuildShare(Control parent)
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, RowCount = 0,
            Padding = new Padding(0, 0, 8, 16)
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var stepCard = Theme.CardPanel();
        stepCard.Dock = DockStyle.Top;
        stepCard.Height = 60;
        var steps = Theme.Label("1  检查游戏      →      2  选择语言和模组      →      3  预览      →      4  安装",
            Theme.Font(10, FontStyle.Bold), Theme.AccentDark, false, 900);
        steps.Dock = DockStyle.Fill;
        steps.TextAlign = ContentAlignment.MiddleLeft;
        steps.Padding = new Padding(18, 0, 0, 0);
        stepCard.Controls.Add(steps);

        var importCard = Theme.CardPanel();
        importCard.AutoSize = true;
        importCard.Dock = DockStyle.Top;
        var title = Theme.SectionTitle("1  检查游戏 / 导入整合包");
        title.Dock = DockStyle.Top;
        var hint = Theme.WrapLabel(
            "选择别人分享给你的整合包（文件夹或 ZIP）。管理器会找出你电脑上已有的模组文件，缺的会在下面列出来；" +
            "在你确认前不会改动游戏。",
            Theme.Small, Theme.Muted, 920);
        hint.Padding = new Padding(0, 0, 0, 8);
        hint.Dock = DockStyle.Top;
        var actions = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = false };
        actions.Controls.Add(Theme.SecondaryButton("选择分享文件夹…", async (_, _) => await PickPackFolderAsync()));
        actions.Controls.Add(Theme.GhostButton("选择 pack.json / ZIP…", async (_, _) => await PickPackFileAsync()));
        actions.Controls.Add(Theme.GhostButton("重新查找文件", async (_, _) => await ReimportPackAsync()));
        _packLanguage.DropDownStyle = ComboBoxStyle.DropDownList;
        Theme.StyleCombo(_packLanguage);
        foreach (var mode in LanguageModeIds.UiOrder)
            _packLanguage.Items.Add(LanguageModeIds.DisplayName(mode));
        _packLanguage.SelectedIndex = 0;
        _packLanguage.Width = 230;
        _packLanguage.Margin = new Padding(10, 4, 4, 0);
        _packLanguage.SelectedIndexChanged += async (_, _) =>
        {
            if (_suppressPackLanguageEvent) return;
            _shell.Host.LanguageMode = (LanguageMode)Math.Max(0, _packLanguage.SelectedIndex);
            if (_shell.Host.LanguageMode == LanguageMode.ThreeDmHybrid) UseBundledHybridFont();
            if ((_shell.Host.PackRoot ?? _packRoot) is not null) await ReimportPackAsync();
        };
        _packStatus.Dock = DockStyle.Top;
        _packStatus.Font = Theme.Font(9, FontStyle.Bold);
        _packStatus.ForeColor = Theme.Muted;
        _packStatus.AutoSize = true;
        _packStatus.Padding = new Padding(0, 10, 0, 6);
        _packStatus.Text = Ui.T("尚未导入分享包。");
        _gameReady.Dock = DockStyle.Top;
        _gameReady.AutoSize = true;
        _gameReady.Font = Theme.Small;
        _gameReady.ForeColor = Theme.Muted;
        _gameReady.Padding = new Padding(0, 6, 0, 2);
        var importLayout = new Panel { Dock = DockStyle.Top, AutoSize = true };
        importLayout.Controls.Add(_packStatus);
        importLayout.Controls.Add(_gameReady);
        importLayout.Controls.Add(actions);
        importLayout.Controls.Add(hint);
        importLayout.Controls.Add(title);
        importLayout.SizeChanged += (_, _) =>
            _packStatus.MaximumSize = new Size(Math.Max(1, importLayout.ClientSize.Width), 0);
        importCard.Controls.Add(importLayout);

        var missingCard = Theme.CardPanel();
        missingCard.Dock = DockStyle.Top;
        missingCard.Height = 240;
        var missingTitle = Theme.SectionTitle("还缺这些文件");
        missingTitle.Dock = DockStyle.Top;
        var missingHint = Theme.WrapLabel("这些模组文件需要你自己下载（模组作者通常不允许转发）。下载后点「选择已下载的文件」，管理器会自动核对是不是同一个文件，不对的会被拒绝。",
            Theme.Small, Theme.Muted, 860);
        missingHint.Padding = new Padding(0, 0, 0, 6);
        missingHint.Dock = DockStyle.Top;
        ConfigureMissingGrid();
        var missingActions = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true, Padding = new Padding(0, 6, 0, 0),
            FlowDirection = FlowDirection.LeftToRight
        };
        missingActions.Controls.Add(Theme.SecondaryButton("一次选择多个已下载的文件…", async (_, _) => await PickMissingSourcesAsync()));
        missingActions.Controls.Add(Theme.GhostButton("只补装已齐备的组件", (_, _) =>
        {
            if (_shell.Host.Plan is null)
            {
                Theme.ShowError(this, "现在还不能安装，请先补齐缺少的文件。");
                return;
            }
            _shell.NavigateTo("preview");
        }));
        missingCard.Controls.Add(_missingGrid);
        missingCard.Controls.Add(missingActions);
        missingCard.Controls.Add(missingHint);
        missingCard.Controls.Add(missingTitle);
        // 不缺文件时不占地方。
        missingCard.Visible = false;
        _missingCard = missingCard;

        var exportCard = Theme.CardPanel();
        exportCard.Dock = DockStyle.Top;
        exportCard.Height = 440;
        var exportTitle = Theme.SectionTitle("导出当前配置");
        exportTitle.Dock = DockStyle.Top;
        var exportHint = Theme.Label(
            "逐源勾选并填写许可/来源；离线版只会内置勾选且许可说明完整的原包，未勾选源只引用。绝不打包游戏目录、" +
            "官方 DLC、存档、账号或私人汉化。",
            Theme.Small, Theme.Muted, false, 920);
        exportHint.Height = 36;
        exportHint.Dock = DockStyle.Top;
        var exportForm = new TableLayoutPanel
        {
            Dock = DockStyle.Top, AutoSize = true, ColumnCount = 4, RowCount = 2,
            Padding = new Padding(0, 8, 0, 2)
        };
        exportForm.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 96));
        exportForm.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        exportForm.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 86));
        exportForm.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100));
        exportForm.Controls.Add(Theme.Label("发布形式", Theme.Font(9, FontStyle.Bold)), 0, 0);
        Theme.StyleCombo(_exportDistribution);
        _exportDistribution.DropDownStyle = ComboBoxStyle.DropDownList;
        _exportDistribution.Items.AddRange(["清单版（只引用原包）", "离线版（内置允许再分发原包）"]);
        _exportDistribution.SelectedIndex = 0;
        _exportDistribution.Dock = DockStyle.Fill;
        exportForm.Controls.Add(_exportDistribution, 1, 0);
        exportForm.SetColumnSpan(_exportDistribution, 3);
        exportForm.Controls.Add(Theme.Label("输出目录", Theme.Font(9, FontStyle.Bold)), 0, 1);
        Theme.StyleText(_exportDir);
        _exportDir.Dock = DockStyle.Fill;
        _exportDir.PlaceholderText = "必须为空的新目录";
        exportForm.Controls.Add(_exportDir, 1, 1);
        exportForm.Controls.Add(Theme.SecondaryButton("浏览…", (_, _) => PickExportDir()), 2, 1);
        exportForm.SetColumnSpan(exportForm.GetControlFromPosition(2, 1)!, 2);

        var licenseTitle = Theme.Label("逐源许可证 / 发布授权与来源", Theme.Font(9, FontStyle.Bold));
        licenseTitle.Dock = DockStyle.Top;
        licenseTitle.Padding = new Padding(0, 4, 0, 4);
        ConfigureLicenseGrid();
        _licenseGrid.Dock = DockStyle.Fill;
        var exportBody = new Panel { Dock = DockStyle.Top, Height = 206, Padding = new Padding(0, 4, 0, 4) };
        exportBody.Controls.Add(_licenseGrid);
        var exportBtn = Theme.SecondaryButton("生成分享包", async (_, _) => await ExportAsync());
        exportBtn.Dock = DockStyle.Bottom;
        exportCard.Controls.Add(exportBtn);
        exportCard.Controls.Add(exportBody);
        exportCard.Controls.Add(licenseTitle);
        exportCard.Controls.Add(exportForm);
        exportCard.Controls.Add(exportHint);
        exportCard.Controls.Add(exportTitle);
        // 导出是整合包作者用的，放到「语言与高级」页。
        _exportCard = exportCard;

        var componentCard = Theme.CardPanel();
        componentCard.Dock = DockStyle.Top;
        componentCard.Height = 520; // room for a full starter pack (~25 items) without a tiny scroll box
        var componentTitle = Theme.SectionTitle("2  选择语言和模组");
        componentTitle.Dock = DockStyle.Top;
        var componentHint = Theme.WrapLabel(
            "【必装】是启动与关键修复，固定安装；【推荐】已经帮你勾好，都是修复和便利功能；【可选】会改变玩法或外观，按喜好勾选。" +
            "游戏汉化在下方下拉框里选。改完点「应用选择并预览」。",
            Theme.Small, Theme.Muted);
        componentHint.Padding = new Padding(0, 0, 0, 8);
        componentHint.Dock = DockStyle.Top;
        _packComponents.Dock = DockStyle.Fill;
        _packComponents.Font = Theme.Body;
        _packComponents.BackColor = Theme.Card;
        _packComponents.BorderStyle = BorderStyle.None;
        _packComponents.CheckOnClick = true;
        // 【必装】不能取消勾选。
        _packComponents.ItemCheck += (_, e) =>
        {
            if (e.Index >= 0 && e.Index < _packComponents.Items.Count &&
                _packComponents.Items[e.Index] is PackItem { Required: true })
                e.NewValue = CheckState.Checked;
            // 二选一：勾上一个，同组的另一个自动取消。
            if (e.NewValue != CheckState.Checked || e.Index < 0 || e.Index >= _packComponents.Items.Count ||
                _packComponents.Items[e.Index] is not PackItem { Group: { Length: > 0 } group }) return;
            for (var i = 0; i < _packComponents.Items.Count; i++)
                if (i != e.Index && _packComponents.Items[i] is PackItem other && _packComponents.GetItemChecked(i) &&
                    string.Equals(other.Group, group, StringComparison.OrdinalIgnoreCase))
                    _packComponents.SetItemChecked(i, false);
        };
        var componentButtons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = true, Padding = new Padding(0, 6, 0, 0)
        };
        componentButtons.Controls.Add(_packLanguage);
        componentButtons.Controls.Add(Theme.SecondaryButton("应用选择并预览", async (_, _) =>
        {
            var selected = _packComponents.CheckedItems.Cast<object>()
                .Select(x => (x as PackItem)?.Id).Where(x => !string.IsNullOrWhiteSpace(x))
                .Cast<string>().ToHashSet(StringComparer.OrdinalIgnoreCase);
            _shell.Host.PackSelectedComponents = selected;
            await ReimportPackAsync();
            // 生成完直接带玩家去预览，不用自己往下找按钮。
            if (_shell.Host.Plan is not null && _shell.Host.PackImport?.MissingSources.Count == 0)
                _shell.NavigateTo("preview");
        }));
        componentCard.Controls.Add(_packComponents);
        componentCard.Controls.Add(componentButtons);
        componentCard.Controls.Add(componentHint);
        componentCard.Controls.Add(componentTitle);

        var previewCard = Theme.CardPanel();
        previewCard.Dock = DockStyle.Top;
        previewCard.Height = 128;
        var previewTitle = Theme.Label("3  预览与最终确认", Theme.H3);
        previewTitle.Dock = DockStyle.Top;
        _previewSummary.Dock = DockStyle.Top;
        _previewSummary.AutoSize = false;
        _previewSummary.Height = 36;
        _previewSummary.Font = Theme.Small;
        _previewSummary.ForeColor = Theme.Muted;
        _previewSummary.Padding = new Padding(0, 4, 0, 2);
        _previewSummary.Text = Ui.T("还没有可以安装的内容。请先导入整合包。");
        _previewButton.Dock = DockStyle.Bottom;
        _previewButton.Height = 36;
        _previewButton.Click += (_, _) =>
        {
            if (_shell.Host.Plan is null)
            {
                Theme.ShowError(this, "还没有可预览的计划。请先导入整合包，或缺包补齐后重试。");
                return;
            }
            _shell.NavigateTo("preview");
        };
        previewCard.Controls.Add(_previewButton);
        previewCard.Controls.Add(_previewSummary);
        previewCard.Controls.Add(previewTitle);

        root.Controls.Add(stepCard);
        root.Controls.Add(importCard);
        root.Controls.Add(componentCard);
        root.Controls.Add(missingCard);
        root.Controls.Add(previewCard);
        parent.Controls.Add(root);
    }

    private void ConfigureLicenseGrid()
    {
        _licenseGrid.AutoGenerateColumns = false;
        _licenseGrid.ReadOnly = false;
        _licenseGrid.AllowUserToAddRows = false;
        _licenseGrid.Columns.Clear();
        _licenseGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Source", HeaderText = "来源原包", FillWeight = 30, ReadOnly = true
        });
        _licenseGrid.Columns.Add(new DataGridViewCheckBoxColumn
        {
            Name = "Allow", HeaderText = "允许内置", FillWeight = 10,
            FalseValue = false, TrueValue = true
        });
        _licenseGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "License", HeaderText = "许可 / 发布授权说明", FillWeight = 38
        });
        _licenseGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Url", HeaderText = "来源页", FillWeight = 32
        });
        _licenseGrid.CellValueChanged += (_, e) =>
        {
            if (_fillingLicenses || e.RowIndex < 0) return;
            if (_licenseGrid.Rows[e.RowIndex].Tag is not string sourceId) return;
            var package = _shell.Host.Packages.FirstOrDefault(p => p.SourceId == sourceId);
            if (package is null) return;
            package.IsRedistributable = Convert.ToBoolean(_licenseGrid.Rows[e.RowIndex]
                .Cells["Allow"].Value ?? false);
            package.LicenseNote = Convert.ToString(_licenseGrid.Rows[e.RowIndex]
                .Cells["License"].Value);
            package.SourceUrl = Convert.ToString(_licenseGrid.Rows[e.RowIndex]
                .Cells["Url"].Value);
            _shell.Host.SaveProfileState();
        };
        Theme.FitColumns(_licenseGrid);
    }

    private void FillLicenseGrid()
    {
        _fillingLicenses = true;
        try
        {
            var selectedKeys = _licenseGrid.Rows.Cast<DataGridViewRow>()
                .Select(r => r.Tag as string).Where(x => x is not null).ToHashSet(StringComparer.OrdinalIgnoreCase);
            _licenseGrid.Rows.Clear();
            foreach (var package in _shell.Host.Packages)
            {
                var index = _licenseGrid.Rows.Add(package.DisplayName,
                    package.IsRedistributable, package.LicenseNote ?? "", package.SourceUrl ?? "");
                _licenseGrid.Rows[index].Tag = package.SourceId;
            }
        }
        finally { _fillingLicenses = false; }
    }

    private void ConfigureMissingGrid()
    {
        _missingGrid.AutoGenerateColumns = false;
        _missingGrid.Dock = DockStyle.Fill;
        _missingGrid.Columns.Clear();
        _missingGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Source", HeaderText = "缺少的模组", FillWeight = 20 });
        _missingGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "File", HeaderText = "需要的文件", FillWeight = 22 });
        // The expected hash is kept for verification and shown on hover; it is not
        // something a new player can act on.
        _missingGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Sha", HeaderText = "预期 SHA-256", FillWeight = 28, Visible = false });
        _missingGrid.Columns.Add(new DataGridViewTextBoxColumn { Name = "Reason", HeaderText = "怎么补齐", FillWeight = 40 });
        _missingGrid.Columns.Add(new DataGridViewButtonColumn
        {
            Name = "Open", HeaderText = "", Text = "打开下载页", UseColumnTextForButtonValue = true, FillWeight = 16
        });
        _missingGrid.Columns.Add(new DataGridViewButtonColumn
        {
            Name = "Pick", HeaderText = "", Text = "选择已下载的文件", UseColumnTextForButtonValue = true, FillWeight = 20
        });
        _missingGrid.CellContentClick += async (_, e) =>
        {
            if (e.RowIndex < 0) return;
            if (_missingGrid.Rows[e.RowIndex].Tag is not PackMissingSource missing) return;
            var column = _missingGrid.Columns[e.ColumnIndex].Name;
            if (column == "Pick") await PickOneMissingAsync(missing);
            else if (column == "Open") OpenSourcePage(missing);
        };
        Theme.FitColumns(_missingGrid);
    }

    private void OpenSourcePage(PackMissingSource missing)
    {
        // The URL comes from someone else's pack.json, so only https is accepted and the
        // full address is shown before the browser opens it.
        if (string.IsNullOrWhiteSpace(missing.SourceUrl) ||
            !Uri.TryCreate(missing.SourceUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
        {
            Theme.ShowError(this, "这个整合包没有提供可用的 https 下载页。请向分享者询问来源。", "没有下载页");
            return;
        }
        var ok = MessageBox.Show(this,
            Ui.T("将在浏览器中打开分享者提供的下载页：") + "\n\n" + uri.AbsoluteUri + "\n\n" +
            Ui.T("请确认网址可信。下载后回到这里点「选择已下载的文件」，管理器会自动核对文件是否正确。"),
            Ui.T("打开下载页"), MessageBoxButtons.OKCancel, MessageBoxIcon.Information);
        if (ok != DialogResult.OK) return;
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
        }
        catch (Exception ex) { Theme.ShowError(this, ex.Message, "打不开网页"); }
    }

    private async Task PickOneMissingAsync(PackMissingSource missing)
    {
        using var dialog = new OpenFileDialog
        {
            Title = "选择 " + missing.FileName,
            Filter = "原包 (*.zip;*.dazip;*.override;*.7z;*.rar)|*.zip;*.dazip;*.override;*.7z;*.rar|所有文件 (*.*)|*.*"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        var hash = Hashing.Sha256File(dialog.FileName);
        if (!string.Equals(hash, missing.ExpectedSha256, StringComparison.OrdinalIgnoreCase))
        {
            Theme.ShowError(this,
                $"{Ui.T("这个文件和需要的不一致，可能是版本不同，或没下载完整。")}\n\nSHA-256\n{missing.ExpectedSha256}\n{hash}",
                "文件不对");
            return;
        }
        _shell.Host.PackSourceOverrides[missing.SourceId] = dialog.FileName;
        await ReimportPackAsync();
    }

    private void BuildLanguage(Control parent)
    {
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, RowCount = 0,
            Padding = new Padding(0, 0, 8, 16)
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var currentCard = Theme.CardPanel();
        currentCard.AutoSize = true;
        currentCard.Dock = DockStyle.Top;
        var title = Theme.SectionTitle("语言单选与现有资源保护");
        title.Dock = DockStyle.Top;
        _currentLanguage.Dock = DockStyle.Top;
        _currentLanguage.AutoSize = true;
        _currentLanguage.Font = Theme.Font(10, FontStyle.Bold);
        _currentLanguage.Padding = new Padding(0, 8, 0, 4);
        var warning = Theme.Label(
            "两套完整汉化不能同时启用。默认保留当前语言；未接管的 TLK/GFX 会保护并阻塞，不会凭目录名删除。老版天邈 EXE 只做检测与手动指引；天邈1.05 压缩包可以直接切换。",
            Theme.Small, Theme.Muted, false, 920);
        warning.Height = 38;
        warning.Dock = DockStyle.Top;
        Theme.StyleCombo(_language);
        _language.DropDownStyle = ComboBoxStyle.DropDownList;
        foreach (var mode in LanguageModeIds.UiOrder)
            _language.Items.Add(LanguageModeIds.DisplayName(mode));
        _language.SelectedIndex = 0;
        _language.Width = 300;
        _language.SelectedIndexChanged += (_, _) =>
        {
            _shell.Host.LanguageMode = (LanguageMode)_language.SelectedIndex;
            UpdateLanguageMessage();
        };
        var comboRow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = false, Padding = new Padding(0, 8, 0, 4) };
        comboRow.Controls.Add(_language);
        comboRow.Controls.Add(Theme.PrimaryButton("生成语言切换预览 →", async (_, _) => await PreviewLanguageSwitchAsync()));
        _languageSource.Dock = DockStyle.Top;
        _languageSource.Font = Theme.Small;
        _languageSource.ForeColor = Theme.Muted;
        _languageSource.AutoSize = true;
        _languageSource.Padding = new Padding(0, 2, 0, 2);
        _languageMessage.Dock = DockStyle.Top;
        _languageMessage.Font = Theme.Small;
        _languageMessage.ForeColor = Theme.Warn;
        _languageMessage.AutoSize = true;
        var langLayout = new Panel { Dock = DockStyle.Top, AutoSize = true };
        langLayout.Controls.Add(_languageMessage);
        langLayout.Controls.Add(_languageSource);
        langLayout.Controls.Add(comboRow);
        langLayout.Controls.Add(warning);
        langLayout.Controls.Add(_currentLanguage);
        langLayout.Controls.Add(title);
        currentCard.Controls.Add(langLayout);
        currentCard.Height = 220;

        var hybridCard = Theme.CardPanel();
        hybridCard.Dock = DockStyle.Top;
        hybridCard.Height = 470;
        var hybridTitle = Theme.SectionTitle("3DM 双语＋混合字体的本机构建");
        hybridTitle.Dock = DockStyle.Top;
        var hybridHint = Theme.Label(
            "仅用于 3DM 双语。生成器必须是玩家选定并确认的固定版本；管理器只传文件路径，输出写入私有暂存目录。" +
            "成功时只替换 USER/packages/core/override/3DM/Language/fonts_en-us.gfx；普通 TLK 与 DLC 不动。" +
            "失败不碰语言目录，可退回标准 3DM 双语。天邈＋混合字体首版不作为兼容承诺。",
            Theme.Small, Theme.Muted, false, 920);
        hybridHint.Height = 54;
        hybridHint.Dock = DockStyle.Top;
        var form = new TableLayoutPanel
        {
            Dock = DockStyle.Top, AutoSize = true, ColumnCount = 3, RowCount = 7,
            Padding = new Padding(0, 6, 0, 6)
        };
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 100));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        form.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 74));
        AddPathRow(form, 0, "游戏 ERF", _erfPath, () => PickFileInto(_erfPath, "ERF (*.erf)|*.erf"));
        AddPathRow(form, 1, "原始 3DM GFX", _gfxPath, () => PickFileInto(_gfxPath, "GFX (*.gfx)|*.gfx"));
        AddPathRow(form, 2, "霞鹜文楷 TTF", _ttfPath, () => PickFileInto(_ttfPath, "字体 (*.ttf)|*.ttf"));
        AddPathRow(form, 3, "固定生成器脚本", _builderPath, () =>
        {
            PickFileInto(_builderPath, "Python (*.py)|*.py");
            RefreshBuilderHash();
        });
        AddPathRow(form, 4, "Python", _pythonPath, () => PickFileInto(_pythonPath, "python.exe|python.exe|可执行文件 (*.exe)|*.exe"));
        _builderHash.Dock = DockStyle.Fill;
        _builderHash.ForeColor = Theme.Muted;
        _builderHash.AutoSize = false;
        Theme.SetHashText(_builderHash, Ui.T("尚未选择生成器"));
        form.Controls.Add(Theme.Label("生成器 SHA-256", Theme.Font(9, FontStyle.Bold)), 0, 5);
        form.Controls.Add(_builderHash, 1, 5);
        Theme.StyleCheckBox(_builderConfirmed);
        _builderConfirmed.Text = Ui.T("我确认这是经过审阅的固定生成器版本，并记录上述哈希");
        form.Controls.Add(_builderConfirmed, 1, 6);
        form.SetColumnSpan(_builderConfirmed, 2);
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = false, Padding = new Padding(0, 4, 0, 4) };
        buttons.Controls.Add(Theme.PrimaryButton("生成到暂存目录", async (_, _) => await BuildHybridAsync()));
        buttons.Controls.Add(Theme.SecondaryButton("关联已核验成品…", async (_, _) =>
            await AssociatePrebuiltAsync()));
        buttons.Controls.Add(Theme.SecondaryButton("改用标准 3DM 双语", async (_, _) =>
        {
            _language.SelectedIndex = (int)LanguageMode.ThreeDmBilingual;
            _shell.Host.LanguageMode = LanguageMode.ThreeDmBilingual;
            await PreviewLanguageSwitchAsync();
        }));
        _hybridStatus.Dock = DockStyle.Top;
        _hybridStatus.Font = Theme.Small;
        _hybridStatus.ForeColor = Theme.Muted;
        _hybridStatus.AutoSize = true;
        _hybridStatus.Text = Ui.T("尚未生成。混合字体是独立组件；音频/文本不重复部署。");
        hybridCard.Controls.Add(buttons);
        hybridCard.Controls.Add(_hybridStatus);
        hybridCard.Controls.Add(form);
        hybridCard.Controls.Add(hybridHint);
        hybridCard.Controls.Add(hybridTitle);

        root.Controls.Add(currentCard);
        root.Controls.Add(hybridCard);
        if (_exportCard is not null) root.Controls.Add(_exportCard);
        parent.Controls.Add(root);
    }

    private static void AddPathRow(TableLayoutPanel form, int row, string label, TextBox text,
        Action browse)
    {
        form.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        form.Controls.Add(Theme.Label(label, Theme.Font(9, FontStyle.Bold)), 0, row);
        Theme.StyleText(text);
        text.Dock = DockStyle.Fill;
        text.ReadOnly = true;
        text.Margin = new Padding(0, 4, 6, 4);
        form.Controls.Add(text, 1, row);
        form.Controls.Add(Theme.SecondaryButton("选择…", (_, _) => browse()), 2, row);
    }

    private void PickFileInto(TextBox target, string filter)
    {
        using var dialog = new OpenFileDialog { Filter = filter, CheckFileExists = true };
        if (dialog.ShowDialog(this) == DialogResult.OK) target.Text = dialog.FileName;
    }

    private void PickExportDir()
    {
        using var dialog = new FolderBrowserDialog { Description = "选择新的空文件夹", UseDescriptionForTitle = true };
        if (dialog.ShowDialog(this) == DialogResult.OK) _exportDir.Text = dialog.SelectedPath;
    }

    private async Task PickPackFolderAsync()
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "选择包含 pack.json 的分享包目录或已解压管理器旁目录",
            UseDescriptionForTitle = true
        };
        if (dialog.ShowDialog(this) == DialogResult.OK)
            await ImportPackAsync(dialog.SelectedPath);
    }

    private async Task PickPackFileAsync()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "选择 pack.json 或分享 ZIP",
            Filter = "分享包 (*.zip;pack.json)|*.zip;pack.json|所有文件 (*.*)|*.*"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        _shell.Host.InvalidatePreview();
        var path = dialog.FileName;
        if (Path.GetFileName(path).Equals("pack.json", StringComparison.OrdinalIgnoreCase))
        {
            await ImportPackAsync(Path.GetDirectoryName(path)!);
            return;
        }
        try
        {
            await _shell.RunBusyAsync("正在安全解包分享 ZIP…",
                (_, _) =>
                {
                    _packRoot = _shell.Host.ExtractPackZip(path);
                    if (_packRoot is null) throw new InvalidDataException("无法解包分享包。");
                    return Task.CompletedTask;
                }, canCancel: false);
            if (_packRoot is not null) await ImportPackAsync(_packRoot);
        }
        catch (Exception ex)
        {
            Theme.ShowError(this, ex.Message, "分享包无法读取");
        }
    }

    private async Task ImportPackAsync(string folder)
    {
        if (_shell.Host.Profile is null || _shell.Host.Inventory is null)
        {
            Theme.ShowError(this, "请先在首页完成游戏检查。");
            return;
        }
        try
        {
            _packRoot = folder;
            _shell.Host.LanguageMode = (LanguageMode)Math.Max(0, _packLanguage.SelectedIndex);
            await _shell.RunBusyAsync("正在检查整合包文件…", async (progress, ct) =>
            {
                var result = await _shell.Host.ImportPackAsync(folder,
                    LanguageModeIds.ToId(_shell.Host.LanguageMode), progress, ct);
                ShowPackResult(result);
            });
            RefreshView();
        }
        catch (Exception ex)
        {
            Theme.ShowError(this, ex.Message, "分享包导入失败");
        }
    }

    private async Task ReimportPackAsync()
    {
        // 以管理器当前导入的整合包为准（启动时可能已切换到管理器所在的新整合包），
        // 不再沿用本页早先记下的旧文件夹。
        if (_shell.Host.PackRoot is not null) _packRoot = _shell.Host.PackRoot;
        if (_packRoot is null)
        {
            _shell.Toast("尚未导入分享包。", true);
            return;
        }
        await ImportPackAsync(_packRoot);
    }

    private sealed record PackItem(string Id, string Label, bool Required = false, string? Group = null)
    {
        public override string ToString() => Label;
    }

    private void FillPackComponents(PackImportResult result)
    {
        _packComponents.Items.Clear();
        if (result.Pack is null) return;
        var selected = _shell.Host.PackSelectedComponents ??
                       new HashSet<string>(result.SelectedComponents, StringComparer.OrdinalIgnoreCase);
        foreach (var component in result.Pack.Components
                     // Keep the author's order inside each group: base, recommended, optional.
                     .OrderBy(c => !c.Optional ? 0 : c.DefaultSelected ? 1 : 2))
        {
            var language = component.RecipeId.StartsWith("3dm", StringComparison.OrdinalIgnoreCase) ||
                           component.RecipeId.StartsWith("tianmiao", StringComparison.OrdinalIgnoreCase) ||
                           component.ComponentId.Contains("hybrid", StringComparison.OrdinalIgnoreCase);
            // 语言组件由下方的语言下拉框决定，不在勾选列表里重复出现（之前会显示一个没勾上的【语言】行，容易误会）。
            if (language) continue;
            var resolved = _shell.Host.DisplayNames.ResolveComponent(component.ComponentId,
                component.RecipeId, component.DisplayName);
            // One tag + name + one short effect.  The old label repeated "可选" twice
            // ("可选 · 语言 · X · 可选：可按需取消").
            var rawEffect = !string.IsNullOrWhiteSpace(component.Description) ? component.Description!
                : component.Optional ? OptionalEffect(component) : "";
            var effectText = rawEffect == "可按需取消" ? "" : Ui.Translate(rawEffect);
            // 推荐 = optional but pre-ticked by the pack author; 可选 = off by default.
            var tag = language ? Ui.T("【语言】") : !component.Optional ? Ui.T("【必装】")
                : component.DefaultSelected ? Ui.T("【推荐】") : Ui.T("【可选】");
            var label = tag + " " + Ui.ModName(resolved) +
                        (string.IsNullOrWhiteSpace(effectText) ? "" : " — " + effectText);
            var required = !language && !component.Optional;
            var index = _packComponents.Items.Add(new PackItem(component.ComponentId, label, required,
                component.ExclusiveGroup));
            _packComponents.SetItemChecked(index, required || selected.Contains(component.ComponentId));
        }
    }

    private static string OptionalEffect(PackComponent component)
    {
        var recipe = component.RecipeId.ToLowerInvariant();
        if (recipe.Contains("respec")) return "重置角色属性与技能";
        if (recipe.Contains("hd") || component.DisplayName.Contains("HD", StringComparison.OrdinalIgnoreCase))
            return "替换环境材质，体积较大";
        if (recipe.Contains("dafix")) return "调整启动/边框，需要单独确认";
        if (recipe.Contains("tactics")) return "增加战术槽，按本篇/觉醒分别选择";
        return "可按需取消";
    }

    private void ShowPackResult(PackImportResult? result)
    {
        _missingGrid.Rows.Clear();
        if (result is null)
        {
            if (_missingCard is not null) _missingCard.Visible = false;
            _packStatus.Text = Ui.T("尚未导入分享包。");
            return;
        }
        FillPackComponents(result);
        foreach (var missing in result.MissingSources)
        {
            var label = Ui.ModName(_shell.Host.DisplayNames.ResolveComponent(missing.SourceId, missing.SourceId,
                missing.SourceId));
            var how = string.IsNullOrWhiteSpace(missing.SourceUrl)
                ? Ui.T("向分享者询问下载地址，下载后选择文件")
                : Ui.T("点「打开下载页」下载，再选择下载好的文件");
            var index = _missingGrid.Rows.Add(label, missing.FileName,
                missing.ExpectedSha256, how);
            _missingGrid.Rows[index].Tag = missing;
            var tip = $"{missing.Reason}。{missing.Instructions}\nSHA-256: {missing.ExpectedSha256}";
            foreach (DataGridViewCell cell in _missingGrid.Rows[index].Cells) cell.ToolTipText = tip;
            _missingGrid.Rows[index].DefaultCellStyle.ForeColor = Theme.Danger;
        }
        if (_missingCard is not null) _missingCard.Visible = result.MissingSources.Count > 0;
        if (result.Errors.Count > 0)
            _packStatus.Text = Ui.T("导入未完成：") +
                               string.Join(Ui.T("；"), result.Errors.Take(2).Select(Ui.Translate));
        else if (result.MissingSources.Count > 0)
            _packStatus.Text = Ui.F("还缺 {0} 个文件，补齐后才能安装。",
                result.MissingSources.Count);
        else if (result.Plan is not null)
            _packStatus.Text = Ui.F("已准备好：会改动 {0} 个文件 · 语言：{1} · {2}",
                result.Plan.FileOps.Count(o => o.Action != FileAction.NoOp) + result.Plan.XmlFiles.Count(x => x.Changed),
                Ui.Translate(LanguageModeIds.DisplayName(LanguageModeIds.Parse(result.LanguageMode))),
                Ui.T(result.Plan.Blockers.Count == 0 ? "可以查看预览" : "还有问题要处理"));
        else
            _packStatus.Text = Ui.T("文件都找到了，但没能生成安装预览。");
        _packStatus.ForeColor = result.MissingSources.Count > 0 || result.Errors.Count > 0
            ? Theme.Danger : Theme.Success;
        if (result.Plan is not null)
        {
            _shell.Host.LanguageMode = LanguageModeIds.Parse(result.LanguageMode);
            _language.SelectedIndex = (int)_shell.Host.LanguageMode;
        }
        UpdatePreviewSummary(result);
    }

    private async Task PickMissingSourcesAsync()
    {
        var result = _shell.Host.PackImport;
        if (result is null || result.MissingSources.Count == 0)
        {
            _shell.Toast("没有缺失项。");
            return;
        }
        using var dialog = new OpenFileDialog
        {
            Title = "选择缺少的文件（文件名可以不同，会自动核对内容）",
            Multiselect = true,
            CheckFileExists = true,
            Filter = "原包 (*.zip;*.dazip;*.override;*.7z;*.rar)|*.zip;*.dazip;*.override;*.7z;*.rar|所有文件 (*.*)|*.*"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        var matched = 0;
        foreach (var path in dialog.FileNames)
        {
            var hash = Hashing.Sha256File(path);
            var missing = result.MissingSources.FirstOrDefault(m =>
                string.Equals(m.ExpectedSha256, hash, StringComparison.OrdinalIgnoreCase));
            if (missing is null) continue;
            _shell.Host.PackSourceOverrides[missing.SourceId] = path;
            matched++;
        }
        if (matched == 0)
        {
            Theme.ShowError(this, "选的文件都不对：内容和需要的不一致，可能是版本不同。", "未匹配");
            return;
        }
        await ReimportPackAsync();
    }

    private async Task ExportAsync()
    {
        if (string.IsNullOrWhiteSpace(_exportDir.Text))
        {
            Theme.ShowError(this, "请选择输出目录。");
            return;
        }
        if (_exportDistribution.SelectedIndex == 1 &&
            !_shell.Host.Packages.Any(p => p.IsRedistributable &&
                                           !string.IsNullOrWhiteSpace(p.LicenseNote)))
        {
            var proceed = MessageBox.Show(this,
                "当前没有任何原包逐源确认可再分发且许可说明完整。离线版仍可导出，但原包只会被引用、不会内置。继续吗？",
                "无内置源", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (proceed != DialogResult.Yes) return;
        }
        try
        {
            PackExportResult? result = null;
            await _shell.RunBusyAsync("正在生成分享包…", async (_, _) =>
            {
                result = await Task.Run(() => _shell.Host.ExportPack(_exportDir.Text.Trim(),
                    _exportDistribution.SelectedIndex == 1, false, ""));
            }, canCancel: false);
            if (result is null) return;
            if (!result.Success)
            {
                Theme.ShowError(this, result.ErrorCode + "：" + result.Message, "导出失败");
                return;
            }
            MessageBox.Show(this,
                $"分享包已生成：\n{result.OutputDirectory}\n\n" +
                $"内置源：{(result.EmbeddedSources.Count == 0 ? "无" : string.Join("、", result.EmbeddedSources))}\n" +
                $"仅引用：{(result.ReferencedOnlySources.Count == 0 ? "无" : string.Join("、", result.ReferencedOnlySources))}\n" +
                (result.Warnings.Count > 0 ? "\n提示：" + string.Join("；", result.Warnings) : ""),
                "分享包完成", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            Theme.ShowError(this, ex.Message, "导出失败");
        }
    }

    private void RefreshBuilderHash()
    {
        if (!string.IsNullOrWhiteSpace(_builderPath.Text) && File.Exists(_builderPath.Text))
        {
            var hash = Hashing.Sha256File(_builderPath.Text);
            Theme.SetHashText(_builderHash, hash);
            _builderConfirmed.Checked = false;
        }
        else Theme.SetHashText(_builderHash, Ui.T("尚未选择生成器"));
    }

    private async Task BuildHybridAsync()
    {
        try
        {
            if (!_builderConfirmed.Checked)
            {
                Theme.ShowError(this, "请先确认固定生成器版本并记录 SHA-256。");
                return;
            }
            var request = new HybridFontRequest
            {
                ErfPath = _erfPath.Text.Trim(),
                OriginalGfxPath = _gfxPath.Text.Trim(),
                TtfPath = _ttfPath.Text.Trim(),
                BuilderPath = _builderPath.Text.Trim(),
                BuilderSha256 = Hashing.Sha256File(_builderPath.Text.Trim()),
                PythonPath = _pythonPath.Text.Trim()
            };
            HybridFontResult? result = null;
            await _shell.RunBusyAsync("正在隔离的暂存目录执行固定生成器…", async (_, _) =>
            {
                result = await Task.Run(() => new HybridFontService(_shell.Host.DataRoot).Build(request));
            }, canCancel: false);
            if (result is null) return;
            if (!result.Success)
            {
                _hybridStatus.Text = result.ErrorCode + "：" + result.Message;
                _hybridStatus.ForeColor = Theme.Danger;
                Theme.ShowError(this, result.Message + "\n\n语言目录未改动。可改用标准 3DM 双语。",
                    "混合字体未生成");
                return;
            }
            _shell.Host.HybridOutputPath = result.OutputPath;
            _shell.Host.HybridOutputSha = result.OutputSha256;
            _shell.Host.LanguageMode = LanguageMode.ThreeDmHybrid;
            _language.SelectedIndex = (int)LanguageMode.ThreeDmHybrid;
            _suppressPackLanguageEvent = true;
            _packLanguage.SelectedIndex = (int)LanguageMode.ThreeDmHybrid;
            _suppressPackLanguageEvent = false;
            _hybridStatus.Text = $"已生成：{Path.GetFileName(result.OutputPath)} · {result.OutputLength:N0} 字节\n" +
                                 $"SHA-256 {result.OutputSha256}";
            _hybridStatus.ForeColor = Theme.Success;
            if (_shell.Host.PackRoot is not null && _shell.Host.PackImport is not null)
            {
                await ReimportPackAsync();
                if (_shell.Host.Plan is not null) _shell.NavigateTo("preview");
            }
            _shell.Toast("混合字体已生成到暂存目录；部署时仍需预览确认。");
        }
        catch (Exception ex)
        {
            Theme.ShowError(this, ex.Message, "生成失败");
        }
    }

    /// <summary>
    /// 整合包若在 extras\3DM混合字体\ 附带了做好的混合字体，选“3DM 双语 + 混合字体”时自动使用，
    /// 新玩家不用自己找文件。已手动关联过的成品优先。
    /// </summary>
    private void UseBundledHybridFont()
    {
        if (!string.IsNullOrEmpty(_shell.Host.HybridOutputPath) && File.Exists(_shell.Host.HybridOutputPath)) return;
        var root = _shell.Host.PackRoot ?? _packRoot;
        if (root is null) return;
        var candidate = Path.Combine(root, "extras", "3DM混合字体", "fonts_en-us.gfx");
        if (!File.Exists(candidate)) return;
        _shell.Host.HybridOutputPath = candidate;
        _shell.Host.HybridOutputSha = Hashing.Sha256File(candidate);
        _hybridStatus.Text = Ui.T("使用整合包附带的混合字体：") + candidate;
        _hybridStatus.ForeColor = Theme.Success;
    }

    private async Task AssociatePrebuiltAsync()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "选择已核验的混合字体成品 fonts_en-us.gfx",
            Filter = "GFX (*.gfx)|*.gfx"
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        if (!Path.GetFileName(dialog.FileName).Equals("fonts_en-us.gfx",
                StringComparison.OrdinalIgnoreCase))
        {
            Theme.ShowError(this, "成品文件名必须是 fonts_en-us.gfx，且只替换该资源。");
            return;
        }
        var hash = Hashing.Sha256File(dialog.FileName);
        if (MessageBox.Show(this,
                "请确认该成品来源、许可以及它基于当前 3DM 双语版本构建。\n\n" +
                "SHA-256：" + hash + "\n\n只关联这一个 GFX，不执行候选。继续？",
                "确认已核验成品", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
            return;
        _shell.Host.HybridOutputPath = dialog.FileName;
        _shell.Host.HybridOutputSha = hash;
        _shell.Host.LanguageMode = LanguageMode.ThreeDmHybrid;
        _language.SelectedIndex = (int)LanguageMode.ThreeDmHybrid;
        _suppressPackLanguageEvent = true;
        _packLanguage.SelectedIndex = (int)LanguageMode.ThreeDmHybrid;
        _suppressPackLanguageEvent = false;
        _hybridStatus.Text = $"已关联成品：{dialog.FileName}\nSHA-256 {hash}";
        _hybridStatus.ForeColor = Theme.Success;
        if (_shell.Host.PackRoot is not null && _shell.Host.PackImport is not null)
        {
            await ReimportPackAsync();
            if (_shell.Host.Plan is not null) _shell.NavigateTo("preview");
        }
    }

    private async Task PreviewLanguageSwitchAsync()
    {
        try
        {
            if (_shell.Host.LanguageMode == LanguageMode.KeepExisting)
            {
                _shell.Toast("保留当前语言；无需生成写入计划。");
                return;
            }
            if (_shell.Host.LanguageMode == LanguageMode.Tianmiao)
            {
                var guide = new LanguageService(_shell.Host.DataRoot)
                    .BuildManualGuide(_shell.Host.Inventory!);
                MessageBox.Show(this, guide, "天邈中文：手动引导", MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }
            if (_shell.Host.PackRoot is not null && _shell.Host.PackImport is not null)
            {
                _suppressPackLanguageEvent = true;
                _packLanguage.SelectedIndex = (int)_shell.Host.LanguageMode;
                _suppressPackLanguageEvent = false;
                await ImportPackAsync(_shell.Host.PackRoot);
                if (_shell.Host.Plan is not null) _shell.NavigateTo("preview");
                return;
            }
            LanguageSwitchResult? result = null;
            await _shell.RunBusyAsync("正在生成唯一语言切换事务预览…",
                async (_, _) => result = await Task.Run(() => _shell.Host.BuildLanguagePlan()),
                canCancel: false);
            if (result?.Plan is null)
            {
                _languageMessage.Text = result?.Message ?? "没有可部署的语言计划。";
                _languageMessage.ForeColor = Theme.Danger;
                Theme.ShowError(this, _languageMessage.Text + "\n\n" +
                                     string.Join("\n", result?.Blockers.Select(b => b.Message) ?? []));
                return;
            }
            _languageMessage.Text = result.Message;
            _languageMessage.ForeColor = result.Plan.Blockers.Count == 0 ? Theme.Success : Theme.Warn;
            _shell.NavigateTo("preview");
        }
        catch (Exception ex)
        {
            Theme.ShowError(this, ex.Message, "语言切换预览失败");
        }
    }

    private void UpdateLanguageMessage()
    {
        var mode = (LanguageMode)_language.SelectedIndex;
        _languageMessage.Text = mode switch
        {
            LanguageMode.KeepExisting => "默认选项：不写入语言文件，现有汉化保持并受保护。",
            LanguageMode.English => "停用管理器确认归属的汉化，恢复安装前基线；未知归属会阻塞。",
            LanguageMode.Tianmiao => "只检测与手动指引；首版不执行旧 EXE，也不猜测删除。",
            LanguageMode.ThreeDmBilingual => "需要已导入的 3DM 双语源包；两套完整汉化在同一事务内互斥。",
            LanguageMode.ThreeDmHybrid => "需要先完成本机混合字体生成；失败不触碰语言目录。",
            LanguageMode.TianmiaoBilingual => "天邈1.05 精修译文，排版同 3DM：对白、回答、物品和技能一行显示“English | 中文”；需要天邈压缩包（整合包已附带）。会在同一事务里停用 3DM。",
            LanguageMode.TianmiaoFont => "天邈1.05 精修纯中文，霞鹜文楷字体；需要天邈压缩包（整合包已附带）。会在同一事务里停用 3DM。",
            _ => ""
        };
        _languageMessage.ForeColor = mode == LanguageMode.KeepExisting ? Theme.Muted : Theme.Warn;
    }

    private void UpdatePreviewSummary(PackImportResult? result)
    {
        var plan = result is null || ReferenceEquals(result.Plan, _shell.Host.Plan) ? _shell.Host.Plan : null;
        if (result?.MissingSources.Count > 0)
        {
            _previewSummary.Text = Ui.T("还缺文件：") +
                string.Join("、", result.MissingSources.Select(m => m.FileName).Take(4)) +
                "。可在上方逐项选择本地文件；未齐备前不会安装。";
            _previewSummary.ForeColor = Theme.Danger;
            _previewButton.Enabled = false;
            _previewButton.Text = Ui.T("等待补齐文件");
            return;
        }
        if (plan is null)
        {
            _previewSummary.Text = Ui.T("还没有可以安装的内容。请先导入整合包。");
            _previewSummary.ForeColor = Theme.Muted;
            _previewButton.Enabled = false;
            _previewButton.Text = Ui.T("查看安装预览 →");
            return;
        }
        var changes = plan.FileOps.Count(o => o.Action != FileAction.NoOp);
        var conflicts = plan.Conflicts.Count(c => c.Blocking);
        var blocked = plan.Blockers.Count > 0 || conflicts > 0;
        if (plan.IsIntegrityCheckOnly && !blocked)
        {
            _previewSummary.Text = Ui.T("文件与注册已一致，无需安装。");
            _previewSummary.ForeColor = Theme.Success;
            _previewButton.Enabled = true;
            _previewButton.Text = Ui.T("查看校对结果 →");
            return;
        }
        _previewSummary.Text =
            blocked
                ? Ui.F("会改动 {0} 个文件，还有问题要在预览页处理。", changes)
                : Ui.F("会改动 {0} 个文件。下一步会列出具体改动，确认后才安装。", changes);
        _previewSummary.ForeColor = blocked ? Theme.Warn : Theme.Success;
        _previewButton.Enabled = true;
        _previewButton.Text = blocked ? Ui.T("去预览处理问题 →") : "查看安装预览 →";
    }

    public void RefreshView()
    {
        var host = _shell.Host;
        _gameReady.Text = host.Profile is null || host.Inventory is null
            ? "第 1 步 · 游戏尚未确认：请先回首页检查游戏与用户数据目录。"
            : "第 1 步 · 游戏与用户数据已就绪，可以导入整合包。";
        _gameReady.ForeColor = host.Profile is null || host.Inventory is null ? Theme.Warn : Theme.Success;
        if (host.Inventory is null)
        {
            _currentLanguage.Text = Ui.T("语言：尚未扫描");
            _languageSource.Text = Ui.T("请先在首页确认路径并完成扫描。");
            UpdatePreviewSummary(host.PackImport);
            Ui.ApplyTo(this);
            return;
        }
        _currentLanguage.Text = $"当前：{host.Inventory.Language.DisplayName}" +
                                (host.Inventory.Language.Managed ? " · 管理器可追踪" : " · 未完全接管");
        _currentLanguage.ForeColor = host.Inventory.Language.UnknownOrMixed ? Theme.Warn : Theme.Ink;
        var source = host.Packages.FirstOrDefault(p => p.IsLanguagePackage &&
            p.Components.Any(c => c.IsLanguage &&
                                  c.RecipeId.StartsWith("3dm", StringComparison.OrdinalIgnoreCase)));
        _languageSource.Text = source is null
            ? "3DM 源包：未导入。可从“模组与导入”拖入由玩家提供的 3DMv3 源。"
            : $"3DM 源包：{source.DisplayName} · {source.SourceSha256[..12]}…";
        _languageSource.ForeColor = source is null ? Theme.Muted : Theme.Success;
        _language.SelectedIndex = (int)host.LanguageMode;
        if (host.Inventory.Language.Current != LanguageMode.KeepExisting &&
            host.LanguageMode == LanguageMode.KeepExisting)
            _currentLanguage.Text += "（下次可显式切换）";
        if (_builderPath.Text.Length == 0 && !string.IsNullOrWhiteSpace(host.Settings.HybridBuilderPath))
            _builderPath.Text = host.Settings.HybridBuilderPath;
        if (_pythonPath.Text.Length == 0 && !string.IsNullOrWhiteSpace(host.Settings.PythonPath))
            _pythonPath.Text = host.Settings.PythonPath;
        if (_erfPath.Text.Length == 0 && host.Profile is not null)
            _erfPath.Text = Path.Combine(host.Profile.GameRoot, "packages", "core", "data", "guiexport.erf");
        if (host.PackRoot is not null) _packRoot = host.PackRoot;
        if (_packRoot is null && !string.IsNullOrWhiteSpace(host.Settings.PendingPackRoot))
            _packRoot = host.Settings.PendingPackRoot;
        if (_packRoot is not null && host.PackImport is not null) ShowPackResult(host.PackImport);
        else UpdatePreviewSummary(host.PackImport);
        if (_packRoot is not null && host.PackImport is null && !_pendingPackAutoTried &&
            host.Profile is not null && host.Inventory is not null && Directory.Exists(_packRoot) &&
            IsHandleCreated)
        {
            _pendingPackAutoTried = true;
            BeginInvoke(async () => await ImportPackAsync(_packRoot));
        }
        FillLicenseGrid();
        UpdateLanguageMessage();
        Ui.ApplyTo(this);
    }
}
