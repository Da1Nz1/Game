using System.Drawing.Drawing2D;

namespace DaoModManager.App;

public static class Theme
{
    public static readonly Color Ink = Color.FromArgb(38, 32, 25);
    public static readonly Color Muted = Color.FromArgb(112, 101, 87);
    public static readonly Color Canvas = Color.FromArgb(245, 240, 231);
    public static readonly Color Card = Color.FromArgb(255, 252, 246);
    public static readonly Color Sidebar = Color.FromArgb(31, 27, 22);
    public static readonly Color SidebarMuted = Color.FromArgb(173, 158, 137);
    public static readonly Color Accent = Color.FromArgb(190, 139, 70);
    public static readonly Color AccentDark = Color.FromArgb(143, 98, 42);
    public static readonly Color AccentPressed = Color.FromArgb(116, 78, 32);
    public static readonly Color AccentSoft = Color.FromArgb(239, 224, 201);
    public static readonly Color Danger = Color.FromArgb(173, 63, 52);
    public static readonly Color DangerSoft = Color.FromArgb(250, 230, 225);
    public static readonly Color Success = Color.FromArgb(62, 118, 83);
    public static readonly Color SuccessSoft = Color.FromArgb(227, 240, 230);
    public static readonly Color Warn = Color.FromArgb(156, 110, 36);
    public static readonly Color WarnSoft = Color.FromArgb(250, 240, 218);
    public static readonly Color Border = Color.FromArgb(222, 213, 199);

    public static Font Font(float size, FontStyle style = FontStyle.Regular) =>
        new("Microsoft YaHei UI", size, style, GraphicsUnit.Point);

    public static readonly Font H1 = Font(17.5f, FontStyle.Bold);
    public static readonly Font H2 = Font(12.5f, FontStyle.Bold);
    public static readonly Font H3 = Font(10.5f, FontStyle.Bold);
    public static readonly Font Body = Font(9.7f);
    public static readonly Font Small = Font(9f);
    public static readonly Font Mono = new("Consolas", 9f, FontStyle.Regular);

    /// <summary>哈希用等宽字体，中文提示用界面字体（Consolas 没有中文，会退回成另一种字体）。</summary>
    public static void SetHashText(Label label, string text)
    {
        label.Font = text.All(char.IsAscii) ? Mono : Small;
        label.Text = text;
    }

    public static Button PrimaryButton(string text, EventHandler? click = null)
    {
        var button = new Button
        {
            Text = text,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(16, 8, 16, 8),
            FlatStyle = FlatStyle.Flat,
            // 白字压在浅金色上对比度不够，主按钮用深一档的金棕色。
            BackColor = AccentDark,
            ForeColor = Color.White,
            Font = Font(9.5f, FontStyle.Bold),
            Cursor = Cursors.Hand,
            UseMnemonic = false,
            UseVisualStyleBackColor = false
        };
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = AccentPressed;
        if (click is not null) button.Click += click;
        return button;
    }

    public static Button SecondaryButton(string text, EventHandler? click = null)
    {
        var button = new Button
        {
            Text = text,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(13, 7, 13, 7),
            FlatStyle = FlatStyle.Flat,
            BackColor = Card,
            ForeColor = Ink,
            Font = Font(9.3f),
            Cursor = Cursors.Hand,
            UseMnemonic = false,
            UseVisualStyleBackColor = false
        };
        button.FlatAppearance.BorderColor = Border;
        button.FlatAppearance.BorderSize = 1;
        button.FlatAppearance.MouseOverBackColor = AccentSoft;
        if (click is not null) button.Click += click;
        return button;
    }

    public static Button GhostButton(string text, EventHandler? click = null)
    {
        var button = new Button
        {
            Text = text,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(8, 4, 8, 4),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.Transparent,
            ForeColor = AccentDark,
            Font = Font(9f, FontStyle.Underline),
            Cursor = Cursors.Hand,
            UseMnemonic = false
        };
        button.FlatAppearance.BorderSize = 0;
        if (click is not null) button.Click += click;
        return button;
    }

    public static Label Label(string text, Font? font = null, Color? color = null,
        bool autoSize = true, int maxWidth = 0)
    {
        var label = new Label
        {
            Text = text,
            Font = font ?? Body,
            ForeColor = color ?? Ink,
            AutoSize = autoSize,
            BackColor = Color.Transparent
        };
        if (maxWidth > 0)
        {
            label.AutoSize = false;
            label.MaximumSize = new Size(maxWidth, 0);
            label.Width = maxWidth;
        }
        return label;
    }

    public static Label SectionTitle(string text) => Label(text, H2, Ink);

    public static Label WrapLabel(string text, Font? font = null, Color? color = null,
        int maxWidth = 900)
    {
        var label = Label(text, font, color);
        label.MaximumSize = new Size(maxWidth, 0);
        // 停靠在顶部的说明按卡片实际宽度换行；固定宽度在窄窗口或高缩放下会超出卡片被裁掉。
        Control? parent = null;
        void Fit(object? sender, EventArgs e)
        {
            if (parent is null || label.Dock != DockStyle.Top) return;
            var width = parent.ClientSize.Width - parent.Padding.Horizontal;
            if (width > 80 && label.MaximumSize.Width != width) label.MaximumSize = new Size(width, 0);
        }
        label.ParentChanged += (s, e) =>
        {
            if (parent is not null) parent.SizeChanged -= Fit;
            parent = label.Parent;
            if (parent is not null) parent.SizeChanged += Fit;
            Fit(s, e);
        };
        return label;
    }

    public static Panel CardPanel()
    {
        var panel = new Panel
        {
            BackColor = Card,
            Padding = new Padding(18, 16, 18, 16),
            Margin = new Padding(0, 0, 0, 12)
        };
        panel.Paint += (_, e) =>
        {
            using var pen = new Pen(Border, 1);
            e.Graphics.DrawRectangle(pen, 0, 0, panel.Width - 1, panel.Height - 1);
        };
        return panel;
    }

    /// <summary>
    /// Uses proportional fixed widths instead of DataGridView Fill mode.  Fill
    /// widths can overflow after process-internal DPI scaling, hiding the last
    /// column behind a horizontal scrollbar; this keeps every header visible.
    /// </summary>
    public static void FitColumns(DataGridView grid)
    {
        if (grid.Columns.Count == 0) return;
        var weights = grid.Columns.Cast<DataGridViewColumn>()
            .Select(c => c.FillWeight > 0 ? c.FillWeight : 100f).ToArray();
        grid.Tag = weights;
        grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
        grid.Resize += (_, _) => RefitColumns(grid);
        grid.RowsAdded += (_, _) => RefitColumns(grid);
        grid.HandleCreated += (_, _) => RefitColumns(grid);
        RefitColumns(grid);
    }

    public static void RefitColumns(DataGridView grid)
    {
        if (grid.IsDisposed || grid.Columns.Count == 0) return;
        var weights = grid.Tag as float[];
        if (weights is null || weights.Length == 0) return;
        var available = Math.Max(80, grid.ClientSize.Width - 40);
        // Hidden columns (e.g. preview hashes) must not reserve width.
        var visible = Enumerable.Range(0, Math.Min(grid.Columns.Count, weights.Length))
            .Where(i => grid.Columns[i].Visible).ToList();
        if (visible.Count == 0) return;
        var total = visible.Sum(i => (double)weights[i]);
        var left = available;
        for (var n = 0; n < visible.Count; n++)
        {
            var i = visible[n];
            var width = n == visible.Count - 1
                ? left
                : (int)Math.Round(available * weights[i] / total);
            width = Math.Max(36, width);
            grid.Columns[i].Width = width;
            left -= width;
        }
    }

    public static DataGridView Grid()
    {
        var grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            BackgroundColor = Card,
            BorderStyle = BorderStyle.None,
            GridColor = Color.FromArgb(235, 229, 219),
            RowHeadersVisible = false,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            ReadOnly = true,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = false,
            AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.None,
            // 行高跟着字体走（字体已含 Windows 缩放），高缩放下文字不会被裁。
            ColumnHeadersHeight = Body.Height + 18,
            RowTemplate = { Height = Body.Height + 15 },
            Font = Body,
            EnableHeadersVisualStyles = false,
            CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal
        };
        grid.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(238, 231, 219);
        grid.ColumnHeadersDefaultCellStyle.ForeColor = Ink;
        grid.ColumnHeadersDefaultCellStyle.Font = Font(9f, FontStyle.Bold);
        grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = Color.FromArgb(238, 231, 219);
        grid.DefaultCellStyle.BackColor = Card;
        grid.DefaultCellStyle.ForeColor = Ink;
        grid.DefaultCellStyle.SelectionBackColor = AccentSoft;
        grid.DefaultCellStyle.SelectionForeColor = Ink;
        grid.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(252, 248, 241);
        grid.AlternatingRowsDefaultCellStyle.SelectionBackColor = AccentSoft;
        grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        return grid;
    }

    public static Label Pill(string text, Color fore, Color back)
    {
        return new Label
        {
            Text = text,
            AutoSize = true,
            Font = Font(8.3f, FontStyle.Bold),
            ForeColor = fore,
            BackColor = back,
            Padding = new Padding(8, 4, 8, 4),
            Margin = new Padding(0, 2, 6, 2)
        };
    }

    public static void StyleCheckBox(ButtonBase box)
    {
        box.Font = Body;
        box.ForeColor = Ink;
        box.BackColor = Color.Transparent;
        box.AutoSize = true;
    }

    public static void StyleText(TextBox box)
    {
        box.Font = Body;
        box.BorderStyle = BorderStyle.FixedSingle;
        box.BackColor = Color.White;
        box.ForeColor = Ink;
    }

    public static void StyleCombo(ComboBox box)
    {
        box.Font = Body;
        box.FlatStyle = FlatStyle.Flat;
        box.BackColor = Color.White;
        box.ForeColor = Ink;
    }

    public static Panel Divider()
    {
        return new Panel { Height = 1, Dock = DockStyle.Top, BackColor = Border, Margin = new Padding(0, 8, 0, 8) };
    }

    public static void ShowError(IWin32Window? owner, string message, string title = "操作未完成")
    {
        MessageBox.Show(owner, Ui.Translate(message), Ui.Translate(title),
            MessageBoxButtons.OK, MessageBoxIcon.Warning);
    }
}
