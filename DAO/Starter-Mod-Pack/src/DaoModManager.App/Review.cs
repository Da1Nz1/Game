namespace DaoModManager.App;

internal static class Review
{
    public static bool Show(Control owner,string title,string body,bool confirm=false)
    {
        var area=Screen.FromControl(owner).WorkingArea;
        using var dialog=new Form { Text=title,StartPosition=FormStartPosition.CenterParent,
            Size=new Size(Math.Min(740,area.Width),Math.Min(560,area.Height)),
            Font=Theme.Body,Padding=new Padding(14),ShowInTaskbar=false };
        var content=new TextBox { Multiline=true,ReadOnly=true,Dock=DockStyle.Fill,
            WordWrap=true,ScrollBars=ScrollBars.Vertical,AccessibleName=title,Text=body,BackColor=Theme.Card };
        var bar=new FlowLayoutPanel { Dock=DockStyle.Bottom,AutoSize=true,FlowDirection=FlowDirection.RightToLeft };
        var close=new Button {Text=Ui.T(confirm?"取消":"关闭"),AutoSize=true,DialogResult=DialogResult.Cancel };
        bar.Controls.Add(close);
        dialog.CancelButton=close;
        if(confirm) bar.Controls.Add(new Button {Text=Ui.T("继续保存"),AutoSize=true,DialogResult=DialogResult.OK});
        dialog.Controls.Add(content);
        dialog.Controls.Add(bar);
        content.Select(0,0);
        return dialog.ShowDialog(owner)==DialogResult.OK;
    }
}
