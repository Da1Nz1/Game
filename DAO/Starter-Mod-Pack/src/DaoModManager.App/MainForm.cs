using DaoModManager.Core.Models;

namespace DaoModManager.App;

public interface IShell
{
    AppHost Host { get; }
    Task RunBusyAsync(string title, Func<IProgress<ProgressEvent>, CancellationToken, Task> work,
        bool canCancel = true);
    void Toast(string message, bool error = false);
    void NavigateTo(string key);
    void RefreshAll();
    void SwitchUiLanguage(UiLanguage language);
}

public interface IPage
{
    void RefreshView();
}

public sealed class MainForm : Form, IShell
{
    public AppHost Host { get; }
    private readonly bool _smokeTest;
    private readonly bool _smokeFull;
    private readonly bool _suppressStartup;
    private readonly Panel _content = new();
    private readonly Panel _header = new();
    private readonly Panel _pageHost = new();
    private readonly Label _title = new();
    private readonly Label _subtitle = new();
    private readonly Label _toast = new();
    private readonly Label _logoSub = new();
    private readonly Label _footer = new();
    private readonly Dictionary<string, Button> _navButtons = new();
    private readonly Dictionary<string, Control> _pages = new();
    private readonly Panel _busyOverlay = new();
    private readonly Label _busyLabel = new();
    private readonly ProgressBar _busyBar = new();
    private readonly Button _busyCancel = new();
    private CancellationTokenSource? _busyCts;
    private System.Windows.Forms.Timer? _toastTimer;
    private string _currentPage = "overview";

    private static readonly (string Key, string Title, string Subtitle)[] PageInfo =
    [
        ("overview", "首页", "先确认游戏状态，再开始装模组"),
        ("mods", "模组", "管理已安装和待安装的模组"),
        ("preview", "安装预览", "确认新增、替换、移出和冲突后一次应用"),
        ("sharelang", "整合包", "检查游戏、选择语言与组件、预览并安装"),
        ("history", "历史与设置", "撤销、恢复、路径、诊断与高级选项")
    ];

    private static readonly (string Key, string Title)[] NavInfo =
    [
        ("overview", "首页"),
        ("mods", "模组"),
        ("sharelang", "整合包"),
        ("history", "历史与设置")
    ];

    public MainForm(bool smokeTest = false, bool smokeFull = false, bool suppressStartup = false, string? dataRoot = null)
    {
        if (suppressStartup && dataRoot is null) throw new ArgumentNullException(nameof(dataRoot));
        Host = new AppHost(dataRoot);
        _smokeTest = smokeTest;
        _smokeFull = smokeFull;
        _suppressStartup = suppressStartup;
        Text = "龙腾世纪：起源 中文模组管理器 · Steam 终极版";
        StartPosition = FormStartPosition.CenterScreen;
        Size = new Size(1360, 860);
        // Logical (96-DPI) sizes.  Together with AutoScaleDimensions below these are
        // scaled by Windows DPI; the minimum is kept small enough that the scaled
        // window still fits a 1280×800 screen at 125%.
        MinimumSize = new Size(960, 620);
        BackColor = Theme.Canvas;
        Font = Theme.Body;
        // 1.1.0 set AutoScaleMode without AutoScaleDimensions, so the scale factor was
        // always 1: fonts grew with Windows scaling but every fixed position/height did
        // not, which is what clipped buttons at 125%.
        // 先挂起布局，等控件全部建好再缩放；否则缩放会在窗口还是空的时候执行，后加的控件不会跟着放大。
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        DoubleBuffered = true;
        DpiChanged += (_,args) =>
        {
            var screen=Screen.FromRectangle(args.SuggestedRectangle).WorkingArea;
            MinimumSize = new Size(Math.Min(960 * args.DeviceDpiNew / 96,screen.Width),
                Math.Min(620 * args.DeviceDpiNew / 96,screen.Height));
        };
        Host.Initialize();
        Ui.Configure(Host.Settings.UiCulture);

        BuildShell();
        BuildPages();
        RefreshShellText();
        if (Ui.Language == UiLanguage.English) Ui.ApplyTo(this);
        ResumeLayout(false);
        PerformLayout();
        Host.Changed += (_, _) =>
        {
            if (IsDisposed) return;
            try
            {
                if (InvokeRequired) BeginInvoke(RefreshAll);
                else RefreshAll();
            }
            catch { }
        };
        FormClosing += OnFormClosing;
    }

    private void BuildShell()
    {
        var sidebar = new Panel
        {
            Dock = DockStyle.Left,
            Width = 236,
            BackColor = Theme.Sidebar,
            Padding = new Padding(16, 20, 16, 16)
        };
        var logo = new Label
        {
            Text = "DAO",
            Font = Theme.Font(24, FontStyle.Bold),
            ForeColor = Theme.Accent,
            AutoSize = true,
            Location = new Point(20, 22)
        };
        _logoSub.Text = "起源 · 中文模组管理器";
        _logoSub.Font = Theme.Font(9.5f, FontStyle.Bold);
        _logoSub.ForeColor = Color.FromArgb(242, 231, 212);
        _logoSub.AutoSize = true;
        _logoSub.Location = new Point(22, 72);
        var logoHint = new Label
        {
            Text = "适用于 Steam 终极版",
            Font = Theme.Font(9f),
            ForeColor = Theme.SidebarMuted,
            AutoSize = true,
            Location = new Point(22, 94)
        };
        sidebar.Controls.AddRange([logo, _logoSub, logoHint]);
        var navTop = 142;
        foreach (var (key, title) in NavInfo)
        {
            var button = new Button
            {
                Text = "  " + title,
                Tag = key,
                TextAlign = ContentAlignment.MiddleLeft,
                FlatStyle = FlatStyle.Flat,
                BackColor = Theme.Sidebar,
                ForeColor = Color.FromArgb(228, 218, 203),
                Font = Theme.Font(9.8f),
                Height = 44,
                Width = 204,
                Location = new Point(0, navTop),
                Cursor = Cursors.Hand,
                Padding = new Padding(18, 0, 0, 0),
                UseMnemonic = false
            };
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = Color.FromArgb(48, 41, 33);
            button.Click += (_, _) => NavigateTo(key);
            _navButtons[key] = button;
            sidebar.Controls.Add(button);
            navTop += 46;
        }
        _footer.Dock = DockStyle.Bottom;
        _footer.Height = 88;
        _footer.Text = "仅在本机处理\n不上传账号、存档或游戏文件";
        _footer.ForeColor = Theme.SidebarMuted;
        _footer.Font = Theme.Font(9f);
        _footer.Padding = new Padding(4, 8, 0, 0);
        sidebar.Controls.Add(_footer);
        sidebar.AutoScroll = true;
        sidebar.SizeChanged += (_,_) =>
        {
            _footer.Visible=sidebar.ClientSize.Height>_navButtons.Values.Max(x=>x.Bottom)+_footer.Height+sidebar.Padding.Bottom;
        };

        _header.Dock = DockStyle.Top;
        _header.Height = 78;
        _header.BackColor = Color.FromArgb(250, 246, 239);
        _header.Padding = new Padding(26, 12, 26, 8);
        _title.Text = "首页";
        _title.Font = Theme.Font(17.5f, FontStyle.Bold);
        _title.ForeColor = Theme.Ink;
        _title.AutoSize = true;
        _title.Location = new Point(26, 12);
        _subtitle.Text = PageInfo[0].Subtitle;
        _subtitle.Font = Theme.Font(9f);
        _subtitle.ForeColor = Theme.Muted;
        _subtitle.AutoSize = true;
        _subtitle.Location = new Point(28, 47);
        _toast.Font = Theme.Font(8.8f, FontStyle.Bold);
        _toast.AutoSize = false;
        _toast.Size = new Size(470, 28);
        _toast.TextAlign = ContentAlignment.MiddleRight;
        _toast.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        _toast.Location = new Point(0, 24);
        _header.Controls.AddRange([_title, _subtitle, _toast]);
        _header.Resize += (_, _) => _toast.Left = _header.Width - _toast.Width - 26;
        _header.Controls.Add(new Panel
        {
            Height = 1, Dock = DockStyle.Bottom, BackColor = Theme.Border
        });

        _pageHost.Dock = DockStyle.Fill;
        _pageHost.Padding = new Padding(24, 18, 24, 18);
        _pageHost.BackColor = Theme.Canvas;
        _content.Dock = DockStyle.Fill;
        _content.Controls.Add(_pageHost);
        _content.Controls.Add(_header);
        Controls.Add(_content);
        Controls.Add(sidebar);

        BuildBusyOverlay();
    }

    private void BuildBusyOverlay()
    {
        _busyOverlay.BackColor = Color.FromArgb(235, 40, 34, 28);
        _busyOverlay.Dock = DockStyle.Fill;
        _busyOverlay.Visible = false;
        var card = new Panel
        {
            Size = new Size(480, 150),
            BackColor = Theme.Card,
            Anchor = AnchorStyles.None
        };
        card.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.Border);
            e.Graphics.DrawRectangle(pen, 0, 0, card.Width - 1, card.Height - 1);
        };
        _busyLabel.Text = "正在处理…";
        _busyLabel.Font = Theme.Font(10, FontStyle.Bold);
        _busyLabel.ForeColor = Theme.Ink;
        _busyLabel.AutoSize = true;
        _busyLabel.Location = new Point(22, 22);
        _busyBar.Location = new Point(22, 56);
        _busyBar.Size = new Size(436, 16);
        _busyBar.Style = ProgressBarStyle.Continuous;
        _busyCancel.Text = "取消";
        _busyCancel.Font = Theme.Font(9);
        _busyCancel.FlatStyle = FlatStyle.Flat;
        _busyCancel.Location = new Point(382, 90);
        _busyCancel.Size = new Size(76, 30);
        _busyCancel.Click += (_, _) =>
        {
            try { _busyCts?.Cancel(); } catch { }
            _busyCancel.Enabled = false;
        };
        card.Controls.AddRange([_busyLabel, _busyBar, _busyCancel]);
        _busyOverlay.Controls.Add(card);
        _busyOverlay.Resize += (_, _) =>
            card.Location = new Point((_busyOverlay.Width - card.Width) / 2,
                (_busyOverlay.Height - card.Height) / 2);
        Controls.Add(_busyOverlay);
        _busyOverlay.BringToFront();
    }

    private void BuildPages(string? initial = null)
    {
        _pages["overview"] = new OverviewPage(this);
        _pages["mods"] = new ModsPage(this);
        _pages["preview"] = new PreviewPage(this);
        _pages["sharelang"] = new ShareLanguagePage(this);
        _pages["history"] = new HistorySettingsPage(this);
        // Pages rebuilt after the form has auto-scaled (UI language switch) are not
        // scaled by WinForms automatically; scale them to the current DPI explicitly.
        // AutoScaleDimensions stays 96 until the form has scaled itself, then holds the real DPI.
        var factor = AutoScaleDimensions.Width / 96f;
        foreach (var page in _pages.Values)
        {
            page.Dock = DockStyle.Fill;
            page.Visible = false;
            if (Math.Abs(factor - 1f) > 0.01f) page.Scale(new SizeF(factor, factor));
            _pageHost.Controls.Add(page);
            Ui.ApplyTo(page);
        }
        ShowPage(initial ?? "overview");
    }

    private void RefreshShellText()
    {
        var info = PageInfo.First(p => p.Key == _currentPage);
        Text = Ui.T("龙腾世纪：起源 中文模组管理器 · Steam 终极版");
        _title.Text = Ui.T(info.Title);
        _subtitle.Text = Ui.T(info.Subtitle);
        _logoSub.Text = Ui.T("起源 · 中文模组管理器");
        _footer.Text = Ui.T("仅在本机处理\n不上传账号、存档或游戏文件");
        _busyLabel.Text = Ui.T("正在处理…");
        _busyCancel.Text = Ui.T("取消");
        foreach (var (key, title) in NavInfo)
            if (_navButtons.TryGetValue(key, out var button))
                button.Text = "  " + Ui.T(title);
    }

    private void ShowPage(string key)
    {
        _currentPage = key;
        foreach (var (k, pageControl) in _pages) pageControl.Visible = k == key;
        RefreshShellText();
        foreach (var (k, button) in _navButtons)
        {
            var active = k == key;
            button.BackColor = active ? Color.FromArgb(52, 44, 35) : Theme.Sidebar;
            button.ForeColor = active ? Theme.Accent : Color.FromArgb(228, 218, 203);
            button.Font = Theme.Font(10.2f, active ? FontStyle.Bold : FontStyle.Regular);
        }
        if (_pages.TryGetValue(key, out var control) && control is IPage page)
        {
            page.RefreshView();
            Ui.ApplyTo(control);
        }
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        // After DPI scaling the default size can exceed small screens; clamp to the
        // working area so the title bar and bottom buttons stay reachable.
        var area = Screen.FromControl(this).WorkingArea;
        MinimumSize = new Size(Math.Min(MinimumSize.Width,area.Width), Math.Min(MinimumSize.Height,area.Height));
        if (Width > area.Width || Height > area.Height)
        {
            Size = new Size(Math.Min(Width, area.Width), Math.Min(Height, area.Height));
            Location = new Point(area.Left + (area.Width - Width) / 2, area.Top + (area.Height - Height) / 2);
        }
    }

    protected override async void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (_suppressStartup)
            return;
        if (_smokeTest)
        {
            if (_smokeFull)
            {
                try
                {
                    await Host.DiscoverAsync();
                    if (Host.Profile is not null) await Host.ScanAsync();
                    foreach (var key in _pages.Keys.ToList())
                    {
                        NavigateTo(key);
                        await Task.Delay(120);
                    }
                    NavigateTo("overview");
                }
                catch (Exception ex)
                {
                    var errorMarker = Environment.GetEnvironmentVariable("DAOMM_SMOKE_MARKER");
                    if (!string.IsNullOrWhiteSpace(errorMarker))
                        File.WriteAllText(errorMarker, $"UI_ERROR {ex}");
                    Close();
                    return;
                }
            }
            var marker = Environment.GetEnvironmentVariable("DAOMM_SMOKE_MARKER");
            if (!string.IsNullOrWhiteSpace(marker))
                File.WriteAllText(marker, $"UI_OK full={_smokeFull} {DateTime.UtcNow:O}");
            var timer = new System.Windows.Forms.Timer { Interval = 1200 };
            timer.Tick += (_, _) => { timer.Stop(); Close(); };
            timer.Start();
            return;
        }
        await StartAsync();
    }

    private async Task StartAsync()
    {
        try
        {
            await RunBusyAsync("正在识别 Steam 与 BioWare 用户目录…", async (_, ct) =>
            {
                await Host.DiscoverAsync();
                if (Host.Profile is not null)
                    await Host.ScanAsync(null, ct);
            }, canCancel: false);
            RefreshAll();
            if (Host.Profile is null)
            {
                Toast("未能唯一确定游戏/用户目录，请在总览中手动确认。", true);
            }
            var pending = Host.PendingTransactionCount();
            if (pending > 0)
            {
                var answer = MessageBox.Show(this,
                    $"发现 {pending} 次没有完成的安装（可能是中途关机或程序被关闭）。\n修复后游戏会回到安装前的状态，之后才能继续安装。现在修复吗？",
                    "需要恢复", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                if (answer == DialogResult.Yes)
                {
                    await RunBusyAsync("正在修复中断的安装…", async (progress, _) =>
                    {
                        var result = await Host.RecoverAsync();
                        if (!result.Success)
                            Toast(result.ErrorCode + "：" + string.Join("；", result.Messages), true);
                        else
                            Toast("恢复完成：" + string.Join("；", result.Messages));
                    }, canCancel: false);
                }
                else Toast("安装写入已锁定，直到恢复完成。", true);
            }
            await TrySiblingPackAsync();
        }
        catch (Exception ex)
        {
            Toast(ex.Message, true);
        }
    }

    private async Task TrySiblingPackAsync()
    {
        if (Host.Profile is null || Host.Inventory is null) return;
        var candidates = new List<string>();
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (var i = 0; i < 3 && dir is not null; i++, dir = dir.Parent)
            candidates.Add(dir.FullName);
        var packRoot = candidates.FirstOrDefault(d => File.Exists(Path.Combine(d, "pack.json")));
        if (packRoot is null) return;
        static string VersionOf(string root)
        {
            try
            {
                using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "pack.json")));
                return doc.RootElement.TryGetProperty("version", out var v) ? v.GetString() ?? "" : "";
            }
            catch { return ""; }
        }
        var previous = Host.PackRoot;
        var switching = previous is not null &&
                        !string.Equals(Path.GetFullPath(previous).TrimEnd('\\', '/'),
                            Path.GetFullPath(packRoot).TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);
        var text = switching
            ? $"上次用的是另一个整合包：\n{previous}（{VersionOf(previous!)}）\n\n" +
              $"管理器所在的整合包是：\n{packRoot}（{VersionOf(packRoot)}）\n\n" +
              "改用管理器所在的这个整合包吗？（推荐。不会自动安装，仍需在预览页确认。）"
            : $"检测到管理器目录附近的分享整合包：\n{Path.Combine(packRoot, "pack.json")}\n\n" +
              "现在导入吗？不会自动安装，安装前还会让你确认。";
        var answer = MessageBox.Show(this, text,
            "发现分享包", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
        if (answer != DialogResult.Yes) return;
        try
        {
            Host.PackSelectedComponents = null;
            Host.PackSourceOverrides.Clear();
            await RunBusyAsync("正在导入同目录分享包…", async (progress, ct) =>
            {
                var result = await Host.ImportPackAsync(packRoot, null, progress, ct);
                if (result is null) throw new InvalidOperationException("无法导入分享包。");
            }, canCancel: false);
            NavigateTo("sharelang");
            Toast("整合包已导入，请选择语言和模组。");
        }
        catch (Exception ex)
        {
            Theme.ShowError(this, ex.Message, "分享包导入失败");
        }
    }

    public async Task RunBusyAsync(string title,
        Func<IProgress<ProgressEvent>, CancellationToken, Task> work, bool canCancel = true)
    {
        _busyCts?.Dispose();
        _busyCts = new CancellationTokenSource();
        _busyLabel.Text = Ui.Translate(title);
        _busyBar.Value = 0;
        _busyBar.Style = ProgressBarStyle.Marquee;
        _busyCancel.Visible = canCancel;
        _busyCancel.Enabled = true;
        _busyOverlay.Visible = true;
        _busyOverlay.BringToFront();
        UseWaitCursor = true;
        var progress = new Progress<ProgressEvent>(p =>
        {
            if (p.Percent is > 0 and <= 100)
            {
                _busyBar.Style = ProgressBarStyle.Continuous;
                _busyBar.Value = Math.Clamp(p.Percent, 0, 100);
            }
            _busyLabel.Text = string.IsNullOrWhiteSpace(p.Message) ? title : p.Message;
        });
        try
        {
            await Task.Yield();
            await work(progress, _busyCts.Token);
        }
        catch (OperationCanceledException)
        {
            Toast("已取消。");
        }
        finally
        {
            _busyOverlay.Visible = false;
            UseWaitCursor = false;
            _busyBar.Style = ProgressBarStyle.Continuous;
        }
    }

    public void Toast(string message, bool error = false)
    {
        if (IsDisposed) return;
        if (InvokeRequired) { BeginInvoke(() => Toast(message, error)); return; }
        var localized = Ui.Translate(message);
        _toast.Text = localized.Length > 72 ? localized[..72] + "…" : localized;
        _toast.ForeColor = error ? Theme.Danger : Theme.Success;
        _toastTimer?.Stop();
        _toastTimer?.Dispose();
        _toastTimer = new System.Windows.Forms.Timer { Interval = 5500 };
        _toastTimer.Tick += (_, _) =>
        {
            _toast.Text = "";
            _toastTimer?.Stop();
        };
        _toastTimer.Start();
    }

    public void NavigateTo(string key)
    {
        if (!_pages.ContainsKey(key)) return;
        ShowPage(key);
    }

    public void RefreshAll()
    {
        foreach (var page in _pages.Values.OfType<IPage>()) page.RefreshView();
        foreach (var control in _pages.Values) Ui.ApplyTo(control);
        RefreshShellText();
    }

    /// <summary>
    /// Switches only the manager UI language; game language, selected components,
    /// local aliases and the current pending plan are intentionally untouched.
    /// </summary>
    public void SwitchUiLanguage(UiLanguage language)
    {
        var culture = language == UiLanguage.English ? "en-US" : "zh-CN";
        if (string.Equals(Host.Settings.UiCulture, culture, StringComparison.OrdinalIgnoreCase))
            return;
        Host.Settings.UiCulture = culture;
        Host.SaveSettings();
        Ui.Configure(culture);
        var key = _currentPage;
        var historyTab = (_pages.TryGetValue("history", out var oldHistory) &&
                          oldHistory is HistorySettingsPage oldPage)
            ? oldPage.GetSelectedTabIndex()
            : 0;
        _pageHost.SuspendLayout();
        foreach (var page in _pages.Values.ToList())
        {
            _pageHost.Controls.Remove(page);
            page.Dispose();
        }
        _pages.Clear();
        BuildPages(key);
        if (_pages.TryGetValue("history", out var newHistory) &&
            newHistory is HistorySettingsPage newPage)
            newPage.SetSelectedTabIndex(historyTab);
        _pageHost.ResumeLayout();
        RefreshShellText();
        Ui.ApplyTo(this);
        RefreshAll();
        NavigateTo(key);
    }

    public bool IsBusy => _busyOverlay.Visible;

    /// <summary>Used by the UI capture harness after process-internal DPI scaling.</summary>
    public void RefitGrids()
    {
        foreach (var control in Descendants(this).Prepend<Control>(this))
            control.PerformLayout();
        foreach (var grid in Descendants(this).OfType<DataGridView>())
            Theme.RefitColumns(grid);
        PerformLayout();
    }

    private static IEnumerable<Control> Descendants(Control root)
    {
        foreach (Control child in root.Controls)
        {
            yield return child;
            foreach (var nested in Descendants(child)) yield return nested;
        }
    }

    /// <summary>Used by the UI capture harness to exercise scrolling at high DPI.</summary>
    public void ScrollCurrentPage(int verticalOffset)
    {
        var page = _pages.Values.FirstOrDefault(p => p.Visible);
        if (page is null) return;
        var scroll = FindScrollable(page);
        if (scroll is null) return;
        scroll.AutoScrollPosition = new Point(0, Math.Max(0, verticalOffset));
    }

    private static ScrollableControl? FindScrollable(Control root)
    {
        if (root is ScrollableControl sc && sc.AutoScroll) return sc;
        foreach (Control child in root.Controls)
        {
            var found = FindScrollable(child);
            if (found is not null) return found;
        }
        return null;
    }

    private void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        if (!Host.IsApplying) return;
        var result = MessageBox.Show(this,
            "正在安装，现在关闭会中断写入，下次打开时需要修复。\n建议等安装完成再关。仍要关闭吗？",
            "正在安装", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
        if (result != DialogResult.Yes) e.Cancel = true;
    }
}
