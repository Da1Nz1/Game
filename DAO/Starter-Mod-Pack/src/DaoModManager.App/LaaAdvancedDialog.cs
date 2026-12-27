using System.Diagnostics;
using DaoModManager.Core.Advanced;
using DaoModManager.Core.Util;

namespace DaoModManager.App;

public sealed class LaaAdvancedDialog : Form
{
    private readonly IShell _shell;
    private readonly TextBox _toolPath = new();
    private readonly Label _toolHash = new();
    private readonly CheckBox _toolConfirmed = new();
    private readonly TextBox _candidatePath = new();
    private readonly Label _status = new();
    private readonly Label _verification = new();
    private readonly Label _guidance = new();
    private readonly Button _patchButton;
    private readonly Button _candidateButton;
    private readonly Button _builtInButton;
    private readonly Label _easyStatus = new();
    private readonly Label _easyHint = new();
    private readonly Button _easyDownload;
    private readonly Button _easyPick;
    private readonly Button _easyOneClick;
    private string? _selectedToolHash;
    private LaaInspection _inspection = new();

    public LaaAdvancedDialog(IShell shell)
    {
        _shell = shell;
        Text = "4GB 内存补丁";
        // 先挂起布局，等控件全部建好再缩放；否则缩放会在窗口还是空的时候执行，后加的控件不会跟着放大。
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(820, 610);
        MinimumSize = new Size(720, 560);
        BackColor = Theme.Canvas;
        Font = Theme.Body;
        ShowInTaskbar = false;

        var header = new Panel
        {
            Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(20, 12, 20, 12), BackColor = Theme.Card
        };
        var title = Theme.Label("4GB 内存补丁", Theme.H2);
        var warning = Theme.Label(
            "老游戏默认只能用 2GB 内存，装了高清材质很容易崩溃。开启 4GB 后能明显减少崩溃。" +
            "原主程序会先备份，随时可以在这里恢复。整合包不会自动替你开启。",
            Theme.Small, Theme.Muted);
        warning.Padding = new Padding(0, 3, 0, 0);
        StackSection(header, title, warning);

        var body = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(18, 14, 18, 12) };
        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, RowCount = 0
        };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        // Recommended path for players: one card, two clicks.
        var easyCard = Theme.CardPanel();
        easyCard.Dock = DockStyle.Top;
        easyCard.AutoSize = true;
        var easyTitle = Theme.Label("推荐：按步骤开启", Theme.H3);
        _easyStatus.AutoSize = true;
        _easyStatus.Font = Theme.Font(10.5f, FontStyle.Bold);
        _easyStatus.Padding = new Padding(0, 6, 0, 2);
        _easyHint.AutoSize = true;
        _easyHint.Font = Theme.Small;
        _easyHint.ForeColor = Theme.Muted;
        _easyHint.Padding = new Padding(0, 0, 0, 6);
        var easyButtons = new FlowLayoutPanel { AutoSize = true, WrapContents = true };
        _easyDownload = Theme.SecondaryButton("① 打开下载页", (_, _) =>
            OpenUrl(_inspection.SteamUnencryptedSourceUrl ?? "https://www.nexusmods.com/dragonage/mods/5989"));
        _easyPick = Theme.PrimaryButton("② 选择下载好的 DAOrigins.exe…", async (_, _) => await PrepareUnencryptedAsync());
        _easyOneClick = Theme.PrimaryButton("一键开启 4GB…", async (_, _) =>
        {
            if (_bundledUnencrypted is not null) await PrepareUnencryptedAsync(_bundledUnencrypted);
            else await PrepareBuiltInAsync();
        });
        easyButtons.Controls.AddRange([_easyDownload, _easyPick, _easyOneClick]);
        StackSection(easyCard, easyTitle, _easyStatus, _easyHint, easyButtons);

        var stateCard = Theme.CardPanel();
        stateCard.Dock = DockStyle.Top;
        stateCard.AutoSize = true;
        var stateTitle = Theme.Label("技术细节（一般不用看）", Theme.H3);
        _status.Dock = DockStyle.Top;
        _status.AutoSize = true;
        _status.Font = Theme.Font(10, FontStyle.Bold);
        _status.Padding = new Padding(0, 7, 0, 3);
        _verification.Dock = DockStyle.Top;
        _verification.AutoSize = true;
        _verification.Font = Theme.Small;
        _verification.ForeColor = Theme.Muted;
        _guidance.Dock = DockStyle.Top;
        _guidance.AutoSize = true;
        _guidance.ForeColor = Theme.Warn;
        _guidance.Padding = new Padding(0, 8, 0, 8);
        var links = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true };
        links.Controls.Add(Theme.GhostButton("NTCore 官方 4GB 工具页", (_, _) =>
            OpenUrl(LaaService.GuidanceUrl)));
        links.Controls.Add(Theme.GhostButton("Steam 受保护构建对照说明", (_, _) =>
            OpenUrl(LaaService.ProtectedBuildUrl)));
        links.Controls.Add(Theme.SecondaryButton("重新检测", (_, _) => Reload()));
        _builtInButton = Theme.PrimaryButton("生成 4GB 副本…", async (_, _) => await PrepareBuiltInAsync());
        links.Controls.Add(_builtInButton);
        StackSection(stateCard, stateTitle, _status, _verification, _guidance, links);

        var pathACard = Theme.CardPanel();
        pathACard.Dock = DockStyle.Top;
        pathACard.AutoSize = true;
        var pathATitle = Theme.Label("路径 A · 修补本机副本（仅已验证构建）", Theme.H3);
        pathATitle.Dock = DockStyle.Top;
        var pathAHint = Theme.Label(
            "管理器把当前 EXE 复制到私有暂存目录，工具只接收该副本；重新读取并核对 LAA 位、构建/版本、长度、" +
            "允许的字节变化和哈希。工具返回 0 不作为成功证据。",
            Theme.Small, Theme.Muted);
        var toolRow = FileRow("4GB 工具 EXE", _toolPath, (_, _) =>
        {
            using var d = new OpenFileDialog { Filter = "4GB 工具 (*.exe)|*.exe" };
            if (d.ShowDialog(this) == DialogResult.OK)
            {
                _toolPath.Text = d.FileName;
                _selectedToolHash = Hashing.Sha256File(d.FileName);
                _toolHash.Text = "SHA-256: " + _selectedToolHash;
                _toolConfirmed.Checked = false;
            }
        });
        _toolHash.Dock = DockStyle.Top;
        _toolHash.AutoSize = true;
        _toolHash.Font = Theme.Mono;
        _toolHash.ForeColor = Theme.Muted;
        Theme.StyleCheckBox(_toolConfirmed);
        _toolConfirmed.Text = "我确认工具来源，并确认上面的固定 SHA-256 与本次选择一致";
        _toolConfirmed.AutoSize = true;
        _toolConfirmed.Padding = new Padding(0, 4, 0, 4);
        _patchButton = Theme.PrimaryButton("修补暂存副本并进入预览", async (_, _) =>
            await PrepareWithToolAsync());
        StackSection(pathACard, pathATitle, pathAHint, toolRow, _toolHash, _toolConfirmed, _patchButton);

        var pathBCard = Theme.CardPanel();
        pathBCard.Dock = DockStyle.Top;
        pathBCard.AutoSize = true;
        var pathBTitle = Theme.Label("路径 B · 玩家自带的替换 EXE（仅哈希/构建匹配且已验证）", Theme.H3);
        pathBTitle.Dock = DockStyle.Top;
        var pathBHint = Theme.Label(
            "只读取候选文件，绝不执行它。候选必须已开启 LAA，并且其哈希、来源、构建和当前游戏版本匹配 LAA-F 证据。",
            Theme.Small, Theme.Muted);
        var candidateRow = FileRow("替换 EXE", _candidatePath, (_, _) =>
        {
            using var d = new OpenFileDialog { Filter = "替换 EXE (*.exe)|*.exe" };
            if (d.ShowDialog(this) == DialogResult.OK) _candidatePath.Text = d.FileName;
        });
        _candidateButton = Theme.SecondaryButton("核验候选并进入预览", async (_, _) =>
            await PrepareCandidateAsync());
        StackSection(pathBCard, pathBTitle, pathBHint, candidateRow, _candidateButton);

        var restoreCard = Theme.CardPanel();
        restoreCard.Dock = DockStyle.Top;
        restoreCard.AutoSize = true;
        var restoreTitle = Theme.Label("启动失败时恢复原版", Theme.H3);
        restoreTitle.Dock = DockStyle.Top;
        var restoreHint = Theme.Label(
            "查找最近一次已提交的 4GB 事务；先检查 Steam 是否在替换后更新了 EXE。外部漂移会阻塞撤销而不是覆盖更新。",
            Theme.Small, Theme.Muted);
        var restoreButton = Theme.SecondaryButton("检查并撤销最近 LAA 事务", async (_, _) => await RestoreLatestAsync());
        StackSection(restoreCard, restoreTitle, restoreHint, restoreButton);

        root.Controls.Add(easyCard);
        root.Controls.Add(stateCard);
        root.Controls.Add(pathACard);
        root.Controls.Add(pathBCard);
        root.Controls.Add(restoreCard);
        body.Controls.Add(root);

        var footer = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(16, 8, 16, 6)
        };
        footer.Controls.Add(Theme.SecondaryButton("关闭", (_, _) => Close()));
        Controls.Add(body);
        Controls.Add(header);
        Controls.Add(footer);
        Shown += (_, _) => Reload();
        ResumeLayout(false);
        PerformLayout();
    }

    private static void StackSection(Panel panel, params Control[] rows)
    {
        foreach (var row in rows.Reverse())
        {
            row.Dock = DockStyle.Top;
            panel.Controls.Add(row);
        }

        panel.SizeChanged += (_, _) =>
        {
            var width = Math.Max(1, panel.ClientSize.Width - panel.Padding.Horizontal);
            foreach (var label in rows.OfType<Label>()) label.MaximumSize = new Size(width, 0);
        };
    }

    private static TableLayoutPanel FileRow(string text, TextBox input, EventHandler select)
    {
        var row = new TableLayoutPanel
        {
            AutoSize = true, ColumnCount = 3, RowCount = 1, Padding = new Padding(0, 4, 0, 4)
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var caption = Theme.Label(text, Theme.Font(9, FontStyle.Bold));
        caption.Anchor = AnchorStyles.Left;
        Theme.StyleText(input);
        input.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        input.ReadOnly = true;
        var browse = Theme.SecondaryButton("选择…", select);
        browse.Anchor = AnchorStyles.Right;
        row.Controls.Add(caption, 0, 0);
        row.Controls.Add(input, 1, 0);
        row.Controls.Add(browse, 2, 0);
        return row;
    }

    private void Reload()
    {
        try
        {
            _inspection = _shell.Host.InspectLaa();
            _status.Text = _inspection.Current.LargeAddressAware switch
            {
                true => "LAA：已开启（当前 EXE 无需自动写入）",
                false => "LAA：未开启",
                _ => "LAA：不可识别"
            };
            _status.ForeColor = _inspection.Current.LargeAddressAware == true ? Theme.Success : Theme.Ink;
            _verification.Text =
                $"构建：{_inspection.Current.BuildId ?? "未知"}\n" +
                $"版本：{_inspection.Current.FileVersion ?? "未知"}  ·  " +
                $"SHA-256：{_inspection.Current.Sha256 ?? "未知"}\n" +
                (_inspection.VerifiedOriginal is { SteamVerified: true }
                    ? $"Steam 实机验证：有证据（{_inspection.VerifiedOriginal.Release} / {_inspection.VerifiedOriginal.Build}）"
                    : "Steam 实机验证：待验证");
            _verification.ForeColor = _inspection.VerifiedOriginal is { SteamVerified: true }
                ? Theme.Success : Theme.Warn;
            _guidance.Text = _inspection.Guidance;
            UpdateEasyCard();
            var allowed = _inspection.CanAutoPatch && !_inspection.AlreadyEnabled;
            _builtInButton.Enabled = _inspection.Current.LargeAddressAware == false;
            _builtInButton.Text = Ui.T(allowed ? "预览启用 4GB…" : "生成 4GB 待实测副本…");
            _patchButton.Enabled = allowed;
            _candidateButton.Enabled = allowed;
            _patchButton.BackColor = allowed ? Theme.AccentDark : Color.FromArgb(190, 183, 172);
            _candidateButton.BackColor = allowed ? Theme.Card : Color.FromArgb(238, 234, 226);
            _toolConfirmed.Enabled = allowed;
            _toolPath.Enabled = allowed;
            _candidatePath.Enabled = allowed;
        }
        catch (Exception ex)
        {
            _status.Text = "无法检测：" + ex.Message;
            _status.ForeColor = Theme.Danger;
            _builtInButton.Enabled = false;
            _patchButton.Enabled = false;
            _candidateButton.Enabled = false;
        }
    }

    private string? _bundledUnencrypted;

    /// <summary>
    /// Looks for the verified unencrypted DAOrigins.exe shipped next to the manager (e.g. in a
    /// starter pack's extras folder). Only an exact SHA-256 match is accepted; nothing is run.
    /// </summary>
    private string? FindBundledUnencrypted()
    {
        var expected = _shell.Host.CreateLaaService().SteamUnencryptedRecord?.OriginalSha256;
        if (string.IsNullOrWhiteSpace(expected)) return null;
        var roots = new List<string>();
        if (_shell.Host.PackRoot is { } pr) roots.Add(pr);
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (var i = 0; i < 3 && dir is not null; i++, dir = dir.Parent) roots.Add(dir.FullName);
        foreach (var root in roots.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            IEnumerable<string> files;
            try
            {
                files = Directory.EnumerateFiles(root, "DAOrigins.exe", new EnumerationOptions
                {
                    RecurseSubdirectories = true, MaxRecursionDepth = 3, IgnoreInaccessible = true,
                    MatchCasing = MatchCasing.CaseInsensitive, AttributesToSkip = FileAttributes.ReparsePoint
                }).Take(10).ToList();
            }
            catch { continue; }
            foreach (var f in files)
            {
                try
                {
                    if (new FileInfo(f).Length > 64L * 1024 * 1024) continue;
                    if (string.Equals(Hashing.Sha256File(f), expected, StringComparison.OrdinalIgnoreCase)) return f;
                }
                catch { }
            }
        }
        return null;
    }

    private void UpdateEasyCard()
    {
        var laa = _inspection.Current.LargeAddressAware;
        var oneClick = laa == false && _inspection.CanAutoPatch;
        var needsUnencrypted = laa == false && !oneClick && _inspection.SteamUnencryptedSourceUrl is not null;
        _bundledUnencrypted = needsUnencrypted ? FindBundledUnencrypted() : null;
        if (_bundledUnencrypted is not null)
        {
            _easyStatus.Text = Ui.T("可以一键开启：整合包里已附带已验证的主程序。");
            _easyStatus.ForeColor = Theme.Ink;
            _easyHint.Text = Ui.T("会先备份 Steam 原主程序，再换成已开启 4GB 的版本，随时可以在这里恢复。" +
                                  "注意：Steam「验证游戏文件完整性」会把它换回原版，那时回来再点一次即可。");
            _easyDownload.Visible = false;
            _easyPick.Visible = false;
            _easyOneClick.Visible = true;
            return;
        }
        _easyStatus.Text = Ui.T(laa switch
        {
            true => "✓ 已开启 4GB，不需要再做什么。",
            false when oneClick => "可以一键开启。",
            false when needsUnencrypted => "还差一步：Steam 自带的主程序是加密的，不能直接改。",
            false => "这个版本的主程序没有验证记录，请看下方技术细节。",
            _ => "无法识别当前主程序。"
        });
        _easyStatus.ForeColor = laa == true ? Theme.Success : laa == false && (oneClick || needsUnencrypted) ? Theme.Ink : Theme.Warn;
        _easyHint.Text = Ui.T(needsUnencrypted
            ? "① 打开下载页，下载社区提供的未加密 DAOrigins.exe（需要免费的 Nexus 账号）。" +
              "② 回到这里选择下载好的文件。管理器会核对它是不是已验证的那个版本，再自动开启 4GB、备份原文件并替换。" +
              "注意：Steam「验证游戏文件完整性」会把它换回原版，那时回来再做一次即可。"
            : oneClick ? "会先备份当前主程序，再只修改其中一个标志位。" : "");
        _easyDownload.Visible = needsUnencrypted;
        _easyPick.Visible = needsUnencrypted;
        _easyOneClick.Visible = oneClick;
    }

    private async Task PrepareUnencryptedAsync(string? path = null)
    {
        if (path is null)
        {
            using var d = new OpenFileDialog
            {
                Title = Ui.T("选择下载好的 DAOrigins.exe"),
                Filter = "DAOrigins.exe|DAOrigins.exe;daorigins.exe|EXE (*.exe)|*.exe"
            };
            if (d.ShowDialog(this) != DialogResult.OK) return;
            path = d.FileName;
        }
        try
        {
            LaaPreparationResult? result = null;
            await _shell.RunBusyAsync("正在核对文件并生成 4GB 主程序…", async (_, _) =>
                result = await Task.Run(() => _shell.Host.CreateLaaService().PrepareFromUnencrypted(path)),
                canCancel: false);
            if (result?.AlreadyEnabled == true)
            {
                _shell.Toast(result.Message ?? "已开启 4GB。");
                Reload();
                return;
            }
            if (result?.Plan is null)
            {
                Theme.ShowError(this, result?.Message ?? "未能准备 4GB 主程序。", "没有改动游戏");
                return;
            }
            ShowPlan(result.Plan);
        }
        catch (Exception ex) { Theme.ShowError(this, ex.Message); }
    }

    private async Task PrepareBuiltInAsync()
    {
        try
        {
            LaaPreparationResult? result = null;
            await _shell.RunBusyAsync("正在生成并核对 4GB 副本…", async (_, _) =>
                result = await Task.Run(() => _shell.Host.CreateLaaService().PrepareBuiltInCopy()), canCancel: false);
            if (result?.Success != true)
            {
                Theme.ShowError(this, result?.Message ?? "无法生成 4GB 副本。");
                return;
            }
            if (result.Plan is not null)
            {
                ShowPlan(result.Plan);
                return;
            }
            MessageBox.Show(this, result.Message + (result.PreparedPath is null ? "" : "\n\n" + result.PreparedPath),
                Ui.T("4GB 副本"), MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex) { Theme.ShowError(this, ex.Message); }
    }

    private void ShowPlan(DaoModManager.Core.Models.DeploymentPlan plan)
    {
        _shell.Host.SetPlan(plan);
        _shell.NavigateTo("preview");
        DialogResult = DialogResult.OK;
    }

    private async Task PrepareWithToolAsync()
    {
        if (!_toolConfirmed.Checked || !File.Exists(_toolPath.Text) || _selectedToolHash is null)
        {
            Theme.ShowError(this, "请选择工具并确认其固定 SHA-256。");
            return;
        }
        try
        {
            LaaPreparationResult? result = null;
            await _shell.RunBusyAsync("正在修补私有副本并校验字节差异…",
                async (_, _) =>
                {
                    result = await Task.Run(() => _shell.Host.CreateLaaService()
                        .PrepareWithTool(new LaaToolPatchRequest
                        {
                            ToolPath = _toolPath.Text,
                            ConfirmedToolSha256 = _selectedToolHash,
                            UserConfirmed = true
                        }));
                }, canCancel: false);
            if (result?.Plan is null)
            {
                Theme.ShowError(this,
                    (result?.ErrorCode ?? "LAA_FAILED") + "：" + (result?.Message ?? "未生成计划"),
                    "未进入替换预览");
                return;
            }
            ShowPlan(result.Plan);
        }
        catch (Exception ex)
        {
            Theme.ShowError(this, ex.Message, "4GB 工具流程失败");
        }
    }

    private async Task PrepareCandidateAsync()
    {
        if (!File.Exists(_candidatePath.Text))
        {
            Theme.ShowError(this, "请选择玩家自带的替换 EXE。");
            return;
        }
        try
        {
            LaaPreparationResult? result = null;
            await _shell.RunBusyAsync("正在只读核验候选 EXE…",
                async (_, _) =>
                {
                    result = await Task.Run(() => _shell.Host.CreateLaaService()
                        .PrepareReplacement(_candidatePath.Text));
                }, canCancel: false);
            if (result?.Plan is null)
            {
                Theme.ShowError(this,
                    (result?.ErrorCode ?? "LAA_FAILED") + "：" + (result?.Message ?? "未生成计划"),
                    "候选未通过");
                return;
            }
            ShowPlan(result.Plan);
        }
        catch (Exception ex)
        {
            Theme.ShowError(this, ex.Message, "候选验证失败");
        }
    }

    private async Task RestoreLatestAsync()
    {
        try
        {
            var tx = _shell.Host.Transactions()
                .Where(t => t.CommitMarker && t.Plan?.Kind == "laa-4gb")
                .OrderByDescending(t => t.CreatedUtc).FirstOrDefault();
            if (tx is null)
            {
                _shell.Toast("没有已提交的 4GB 高级事务。");
                return;
            }
            var preview = _shell.Host.PreviewUndo(tx.TransactionId);
            if (!preview.CanUndo)
            {
                Theme.ShowError(this,
                    "恢复预览被阻塞，未改动 EXE：\n" +
                    string.Join("\n", preview.Blockers.Select(b => $"[{b.Code}] {b.Message}")),
                    "不能恢复");
                return;
            }
            if (MessageBox.Show(this,
                    "将撤销最近一次 4GB 替换并恢复备份 EXE。\n确认？",
                    "恢复原版", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                return;
            var result = await _shell.Host.UndoAsync(tx.TransactionId);
            MessageBox.Show(this, result.Message, result.Success ? "已恢复" : "未恢复",
                MessageBoxButtons.OK, result.Success ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
            Reload();
        }
        catch (Exception ex)
        {
            Theme.ShowError(this, ex.Message, "恢复失败");
        }
    }

    private void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true }); }
        catch (Exception ex) { Theme.ShowError(this, ex.Message); }
    }
}
