using DaoModManager.Core.Models;
using DaoModManager.Core.Planning;

namespace DaoModManager.App;

public sealed class ConflictResolutionDialog : Form
{
    private readonly List<PlanConflict> _conflicts;
    private readonly Dictionary<string, string> _decisions;
    private readonly ListBox _list = new();
    private readonly FlowLayoutPanel _options = new();

    public IReadOnlyDictionary<string, string> Decisions => _decisions;

    public ConflictResolutionDialog(IReadOnlyList<PlanConflict> conflicts,
        IReadOnlyDictionary<string, string> current)
    {
        _conflicts = conflicts.ToList();
        _decisions = new Dictionary<string, string>(current, StringComparer.OrdinalIgnoreCase);
        // 整合包已经预先决定好的，直接显示为已选好；否则玩家会以为每一项都要自己选。
        foreach (var c in _conflicts.Where(c => !string.IsNullOrWhiteSpace(c.ChosenSha256)))
            _decisions.TryAdd(c.ConflictId, c.ChosenSha256!);
        Text = "解决冲突";
        // 先挂起布局，等控件全部建好再缩放；否则缩放会在窗口还是空的时候执行，后加的控件不会跟着放大。
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(860, 590);
        MinimumSize = new Size(720, 500);
        BackColor = Theme.Canvas;
        Font = Theme.Body;
        ShowInTaskbar = false;

        var header = new Panel { Dock = DockStyle.Top, Height = 76, BackColor = Theme.Card };
        var title = Theme.Label("需要明确选择的内容", Theme.H2);
        title.Location = new Point(20, 15);
        var hint = Theme.Label("管理器不会按目录名、ZIP 顺序或拖拽顺序猜测游戏读取优先级。", Theme.Small, Theme.Muted);
        hint.Location = new Point(21, 44);
        header.Controls.AddRange([title, hint]);

        var body = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Padding = new Padding(18, 14, 18, 8)
        };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 260));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        _list.Dock = DockStyle.Fill;
        _list.HorizontalScrollbar = true;
        _list.IntegralHeight = false;
        _list.Font = Theme.Body;
        _list.BackColor = Theme.Card;
        _list.BorderStyle = BorderStyle.FixedSingle;
        _list.SelectedIndexChanged += (_, _) => RenderOptions();
        var listPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 0, 12, 0) };
        var listTitle = Theme.Label("冲突", Theme.H3);
        listTitle.Dock = DockStyle.Top;
        listPanel.Controls.Add(_list);
        listPanel.Controls.Add(listTitle);
        _options.Dock = DockStyle.Fill;
        _options.FlowDirection = FlowDirection.TopDown;
        _options.WrapContents = false;
        _options.AutoScroll = true;
        _options.BackColor = Theme.Card;
        _options.Padding = new Padding(16, 12, 16, 12);
        _options.ClientSizeChanged += (_, _) => FitLabels();
        Shown += (_, _) => FitLabels();
        var optionsPanel = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Card, Padding = new Padding(1) };
        optionsPanel.Controls.Add(_options);
        optionsPanel.Paint += (_, e) =>
        {
            using var pen = new Pen(Theme.Border);
            e.Graphics.DrawRectangle(pen, 0, 0, optionsPanel.Width - 1, optionsPanel.Height - 1);
        };
        body.Controls.Add(listPanel, 0, 0);
        body.Controls.Add(optionsPanel, 1, 0);

        var footer = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 58,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(18, 12, 18, 10),
            BackColor = Theme.Canvas
        };
        var ok = Theme.PrimaryButton("保存选择并重新预览", (_, _) => { DialogResult = DialogResult.OK; Close(); });
        var cancel = Theme.SecondaryButton("取消", (_, _) => { DialogResult = DialogResult.Cancel; Close(); });
        var keepAll = Theme.GhostButton("没选的都保留现有", (_, _) =>
        {
            ComponentHealth.KeepRemainingInstalled(_conflicts, _decisions);
            RefreshList();
        });
        footer.Controls.AddRange([ok, cancel, keepAll]);

        Controls.Add(body);
        Controls.Add(header);
        Controls.Add(footer);
        // 先列还没决定的。
        _conflicts.Sort((a, b) => _decisions.ContainsKey(a.ConflictId).CompareTo(_decisions.ContainsKey(b.ConflictId)));
        RefreshList();
        Ui.ApplyTo(this);
        ResumeLayout(false);
        PerformLayout();
    }

    private void FitLabels()
    {
        var available = _options.ClientSize.Width - _options.Padding.Horizontal - SystemInformation.VerticalScrollBarWidth;
        if (available < 180) return;
        foreach (var label in _options.Controls.OfType<Label>())
            label.MaximumSize = new Size(available - label.Margin.Horizontal, 0);
    }

    private void RefreshList()
    {
        var selected = _list.SelectedIndex;
        _list.Items.Clear();
        foreach (var c in _conflicts)
        {
            var mark = _decisions.ContainsKey(c.ConflictId) ? "✓ " : "";
            _list.Items.Add($"{mark}{c.ResourceKey}");
        }
        if (_list.Items.Count > 0) _list.SelectedIndex = Math.Clamp(selected, 0, _list.Items.Count - 1);
    }

    private void RenderOptions()
    {
        while (_options.Controls.Count > 0) _options.Controls[0].Dispose();
        if (_list.SelectedIndex < 0 || _list.SelectedIndex >= _conflicts.Count) return;
        var conflict = _conflicts[_list.SelectedIndex];
        var kind = Theme.WrapLabel(conflict.ResourceKey + " · " + Ui.T(KindLabel(conflict.Kind)),
            Theme.H3, Theme.Ink, Math.Max(240, _options.ClientSize.Width - 40));
        // 说明必须看得见：选错会让新装的模组缺文件。能用大白话说清的就不显示技术说明。
        var plain = conflict.Kind is "resource_content" or "target_collision";
        var message = Theme.WrapLabel(plain
            ? Ui.T("不止一个模组带了这个文件，内容不同，只能用其中一个。")
            : Ui.Translate(conflict.Message), Theme.Body, Theme.Ink, 500);
        var mixed = conflict.Candidates.Any(c => c.IsInstalled) && conflict.Candidates.Any(c => !c.IsInstalled);
        var evidence = Theme.WrapLabel(plain && mixed
            ? Ui.T("选现有会跳过新文件。选新部署后若仍有其他副本，请先备份，再移开确认不用的副本并重新扫描。")
            : plain ? "" : conflict.PriorityEvidence, Theme.Body, Theme.Muted, 500);
        message.Margin = new Padding(3, 6, 3, 4);
        evidence.Margin = new Padding(3, 0, 3, 10);
        evidence.Visible = evidence.Text.Length > 0;
        _options.Controls.Add(kind);
        _options.Controls.Add(message);
        _options.Controls.Add(evidence);
        var current = _decisions.GetValueOrDefault(conflict.ConflictId);
        var undecided = new RadioButton
        {
            Text = Ui.T("尚未决定（应用会被阻止）"),
            Checked = string.IsNullOrEmpty(current),
            AutoSize = true,
            Tag = null
        };
        Theme.StyleCheckBox(undecided);
        _options.Controls.Add(undecided);
        var group = new List<RadioButton> { undecided };
        foreach (var candidate in conflict.Candidates)
        {
            var label = candidate.IsInstalled ? Ui.T("[现有] ") : Ui.T("[新部署] ");
            var detail = candidate.Path + "\nSHA-256 " +
                candidate.Sha256[..Math.Min(16, candidate.Sha256.Length)] + "…" +
                (candidate.SourceId.Length > 0 ? " · " + candidate.SourceId : "");
            var radio = new RadioButton
            {
                Text = label,
                Checked = !string.IsNullOrEmpty(current) &&
                          string.Equals(current, candidate.Sha256, StringComparison.OrdinalIgnoreCase),
                AutoSize = false,
                MaximumSize = new Size(Math.Max(240, _options.ClientSize.Width - 48), 0),
                Tag = candidate.Sha256
            };
            Theme.StyleCheckBox(radio);
            radio.AutoSize = true;
            group.Add(radio);
            _options.Controls.Add(radio);
            var path = Theme.WrapLabel(detail, Theme.Small, Theme.Muted, 420);
            path.Margin = new Padding(24, 0, 0, 8);
            path.Click += (_, _) => radio.Checked = true;
            radio.AccessibleDescription = detail;
            _options.Controls.Add(path);
        }
        FitLabels();
        foreach (var radio in group)
        {
            radio.CheckedChanged += (_, _) =>
            {
                if (!radio.Checked) return;
                if (radio.Tag is string sha) _decisions[conflict.ConflictId] = sha;
                else _decisions.Remove(conflict.ConflictId);
                RefreshList();
            };
        }
    }

    private static string KindLabel(string kind) => kind switch
    {
        "target_collision" => "写冲突",
        "resource_content" => "同名异内容",
        "intra_package_same_name" => "包内重名",
        "same_copy" => "相同副本",
        "protected_resource" => "受保护汉化",
        "dafix_loader_conflict" => "DAFix loader",
        "dafix_existing_file" => "DAFix 文件",
        _ => kind
    };
}
