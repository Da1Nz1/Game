using DaoModManager.Core.Detection;
using System.Text;
namespace DaoModManager.App;

internal sealed class PortableDialog:Form
{
    private readonly CancellationTokenSource stop=new();
    private readonly TextBox text=new(){Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,BackColor=SystemColors.Window};
    private readonly ProgressBar bar=new(){Dock=DockStyle.Top,Height=10};
    private readonly Button save=new(){AutoSize=true,Enabled=false};
    private readonly Button done=new(){AutoSize=true};
    private bool running=true;
    public PortableDialog(bool en)
    {
        string L(string cn,string english)=>en?english:cn;
        Text=L("DAO · 电脑兼容性检查","DAO · Compatibility check");
        StartPosition=FormStartPosition.CenterScreen;
        var area=Screen.PrimaryScreen?.WorkingArea??new Rectangle(0,0,800,600);
        Size=new Size(Math.Min(720,area.Width),Math.Min(550,area.Height));
        Font=new Font("Microsoft YaHei UI",10);Padding=new Padding(14);
        save.Text=L("导出报告…","Save report…");done.Text=L("取消","Cancel");
        text.Text=L("正在检查游戏位置、显示设置和文件完整性…","Checking locations, display settings and content…");
        text.AccessibleName=Text;bar.AccessibleName=L("完整性进度","Integrity check progress");
        var footer=new FlowLayoutPanel{Dock=DockStyle.Bottom,AutoSize=true,FlowDirection=FlowDirection.RightToLeft};
        footer.Controls.AddRange([done,save]); Controls.AddRange([text,bar,footer]);
        CancelButton=done;done.Click+=(_,_)=>Close();
        FormClosing+=(_,e)=>{if(running&&e.CloseReason==CloseReason.UserClosing){e.Cancel=true;stop.Cancel();done.Enabled=false;}};
        save.Click+=(_,_)=>{
            using var picker=new SaveFileDialog{FileName="DAO-compatibility.txt",Filter="Text (*.txt)|*.txt",OverwritePrompt=true};
            if(picker.ShowDialog(this)!=DialogResult.OK)return;
            try{File.WriteAllText(picker.FileName,text.Text,new UTF8Encoding(true));}
            catch{MessageBox.Show(this,L("无法保存，请换一个可写位置。","Cannot save. Choose a writable folder."),Text);}
        };
        Shown+=async (_,_)=>{
            var progress=new Progress<int>(p=>{if(!IsDisposed&&running)bar.Value=p;});
            try{
                var root=Directory.GetParent(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory))!.FullName;
                var report=await Task.Run(()=>PortableCheck.Run(root,en,stop.Token,progress));
                if(!IsDisposed){text.Text=report;text.Select(0,0);save.Enabled=true;}
            }catch(OperationCanceledException){}
            catch{if(!IsDisposed)text.Text=L("检查未完成，请确认文件和权限。","Check incomplete. Review files and permissions.");}
            finally{running=false;if(!IsDisposed){bar.Visible=false;done.Text=L("关闭","Close");if(stop.IsCancellationRequested)Close();}}
        };
        FormClosed+=(_,_)=>stop.Dispose();
    }
}
