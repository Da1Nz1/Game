namespace DaoModManager.App;

public sealed class PromptDialog : Form
{
    public string Value => _text.Text;
    private readonly TextBox _text;

    public PromptDialog(string title, string label, string initial)
    {
        Text = title;
        // 先挂起布局，等控件全部建好再缩放；否则缩放会在窗口还是空的时候执行，后加的控件不会跟着放大。
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(520, 190);
        MinimumSize = new Size(420, 180);
        BackColor = Theme.Canvas;
        Font = Theme.Body;
        ShowInTaskbar = false;
        var caption = Theme.Label(label, Theme.Body, Theme.Ink, false, 460);
        caption.Location = new Point(20, 18);
        caption.Height = 38;
        _text = new TextBox { Text = initial, Location = new Point(20, 62), Width = 464, Font = Theme.Body };
        var ok = Theme.PrimaryButton("保存", (_, _) => { DialogResult = DialogResult.OK; Close(); });
        ok.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        ok.Location = new Point(400, 110);
        var cancel = Theme.SecondaryButton("取消", (_, _) => { DialogResult = DialogResult.Cancel; Close(); });
        cancel.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;
        cancel.Location = new Point(315, 108);
        Controls.AddRange([caption, _text, ok, cancel]);
        AcceptButton = ok;
        CancelButton = cancel;
        ResumeLayout(false);
        PerformLayout();
    }
}
