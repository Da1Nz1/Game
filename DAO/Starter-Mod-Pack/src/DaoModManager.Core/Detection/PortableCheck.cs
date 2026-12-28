using System.Text.Json;
using DaoModManager.Core.Util;
using DaoModManager.Core.Display;
using DaoModManager.Core.Security;
using System.Runtime.InteropServices;

namespace DaoModManager.Core.Detection;

/// <summary>Read-only checks. Only fixed captions, counts and environment properties enter the report.</summary>
public static class PortableCheck
{
    public static (int Good,int Total) Verify(string root,CancellationToken ct=default,IProgress<int>? progress=null)
    {
        var manifest=SafePath.CombineUnderRoot(root,"pack.json");
        SafePath.EnsureNoEscapingReparsePoint(root,manifest);
        ct.ThrowIfCancellationRequested();
        using var file=File.OpenRead(manifest);
        if(file.Length>4194304) throw new InvalidDataException();
        var bytes=new byte[(int)file.Length];file.ReadExactly(bytes);
        using var doc=JsonDocument.Parse(bytes.AsMemory(bytes.AsSpan().StartsWith(new byte[]{239,187,191})?3:0));
        var entries=doc.RootElement.GetProperty("sources");
        var count=entries.GetArrayLength();
        if(count is <1 or >1024) throw new InvalidDataException();
        int ok=0;
        HashSet<string> seen=new(StringComparer.OrdinalIgnoreCase);
        foreach(var x in entries.EnumerateArray())
        {
            ct.ThrowIfCancellationRequested();
            var name=SafePath.ValidateRelative(x.GetProperty("payloadPath").GetString()).Replace('\\','/');
            if(!name.StartsWith("payload/",StringComparison.OrdinalIgnoreCase)||!seen.Add(name))throw new InvalidDataException();
            var path=SafePath.CombineUnderRoot(root,name);
            var sha=x.GetProperty("sha256").GetString();
            try
            {
                SafePath.EnsureNoEscapingReparsePoint(root,path);
                if(File.Exists(path) && (File.GetAttributes(path)&FileAttributes.Offline)==0 &&
                   Hashing.IsHexSha256(sha))
                {
                    using var input=File.OpenRead(path);
                    using var hash=System.Security.Cryptography.IncrementalHash.CreateHash(System.Security.Cryptography.HashAlgorithmName.SHA256);
                    byte[] buf=new byte[131072];
                    int n;
                    while((n=input.Read(buf))>0){ct.ThrowIfCancellationRequested();hash.AppendData(buf,0,n);}
                    if(Convert.ToHexString(hash.GetHashAndReset()).Equals(sha,StringComparison.OrdinalIgnoreCase))ok++;
                }
            }
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or PathSafetyException) { }
            progress?.Report(100*seen.Count/count);
        }
        return (ok,count);
    }

    public static string Run(string root,bool english,CancellationToken ct,IProgress<int>? progress=null)
    {
        string L(string cn,string en)=>english?en:cn;
        var lines=new List<string>{L("DAO 兼容性自检 · 1.4","DAO compatibility check · 1.4"),
            $"Windows {Environment.OSVersion.Version} / {RuntimeInformation.OSArchitecture} / .NET {Environment.Version}"};
        void Check(bool ok,string zh,string en)=>lines.Add((ok?"[OK] ":"[!] ")+L(zh,en));
        Check(RuntimeInformation.ProcessArchitecture==Architecture.X64,"管理器架构 x64","Manager architecture x64");
        Check(File.Exists(Path.Combine(root,"manager","third_party","7zip","7z.exe")) &&
              File.Exists(Path.Combine(root,"manager","third_party","7zip","7z.dll")),"随包 7-Zip 文件在位","Bundled 7-Zip files present");
        void Space(string label,string path)
        {
            try{
                var drive=new DriveInfo(Path.GetPathRoot(Path.GetFullPath(path))!);
                lines.Add($"{label}   {drive.AvailableFreeSpace/1048576:N0} MiB "+L("可用","free"));
            } catch {lines.Add("[!] "+label+" "+L("空间未知","space unavailable"));}
        }
        Space("PACK",root);Space("DATA (default)",AppPaths.DefaultDataRoot);
        try
        {
            var scan=new PathDiscovery().Discover();
            var games=scan.GameCandidates.Where(c=>c.IsValid).ToList();
            var users=scan.UserCandidates.Where(c=>c.IsValid).ToList();
            Check(File.Exists(AppPaths.FindSteamExe(scan.SteamPath)),"已找到 Steam","Steam found");
            Check(games.Count==1,$"游戏目录候选 {games.Count} 个",$"Game folders found: {games.Count}");
            Check(users.Count==1,$"文档目录候选 {users.Count} 个",$"User folders found: {users.Count}");
            if(games.Count==1){
                var game=games[0].Path;Space("GAME",game);
                var cfg=Path.Combine(game,"bin_ship","DAFix.ini");
                if(File.Exists(cfg) && new FileInfo(cfg).Length < 1048576 &&
                   (File.GetAttributes(cfg)&FileAttributes.Offline)==0)
                {
                    bool borderless=false;
                    foreach(var row in File.ReadLines(cfg))
                    {
                        var entry=row.Split(';',2)[0].Trim();
                        if(entry.StartsWith('['))borderless=entry.Equals("[Borderless Windowed]",StringComparison.OrdinalIgnoreCase);
                        if(borderless && entry.Replace(" ","").Replace("\t","").Equals("Enabled=true",StringComparison.OrdinalIgnoreCase))
                        {
                            lines.Add(L("[!] DAFix 已开启无边框。请退出游戏后再改窗口模式，避免游戏内用 Alt+Enter 切换。","[!] DAFix borderless enabled. Exit before changing window mode. Avoid toggling Alt+Enter in game."));
                            break;
                        }
                    }
                }
                lines.Add(File.Exists(Path.Combine(game,"packages","core_ep1","data","designerscripts.erf"))?
                    L("检测到觉醒资源，脚本版本在预览时核验。","Awakening resources found. Preview verifies the script version."):
                    L("未发现觉醒核心资源，仅适用本篇。","No Awakening core resources. Base game only."));
            }
            if(users.Count==1){
                var user=users[0].Path; Space("USER",user);
                var path=GameDisplaySettings.PathFor(user);
                if(!File.Exists(path))lines.Add(L("[!] 请先启动游戏一次，再复核画面设置。","[!] Start the game once before checking video options."));
                else if((File.GetAttributes(path)&FileAttributes.Offline)!=0) lines.Add(L("[!] 配置文件尚未保存在本机。","[!] Settings not available offline."));
                else{
                    var video=GameDisplaySettings.Read(user);
                    lines.Add($"INI  {video.Width} × {video.Height}  "+(video.FullScreen==false?L("窗口","windowed"):video.FullScreen==true?L("全屏","fullscreen"):L("模式未知","unknown mode")));
                }
            }
            if(games.Count!=1||users.Count!=1)lines.Add(L("请在首页详细信息确认位置，首次启动后再检查。","Confirm locations on the home page and recheck after first launch."));
        }
        catch{lines.Add(L("[!] 目录或画面检测未完成，请手动核对。","[!] Folder or video check incomplete. Check manually."));}
        try {
            var x=Verify(root,ct,progress);
            Check(x.Good==x.Total,$"清单来源文件一致 {x.Good}/{x.Total}",$"Source files matching manifest: {x.Good}/{x.Total}");
        }catch(OperationCanceledException){throw;}
        catch{lines.Add(L("[!] 无法验证清单，请完整解压。","[!] Cannot validate manifest. Extract the complete package."));}
        lines.Add(L("这里只读检测，不探测写入权限，不读取存档。仅显示配置值，游戏首次启动后请复查。无边框与窗口切换异常时请退出游戏后处理。","Read-only. No write test or save inspection. Recheck settings after first launch. Exit the game before troubleshooting borderless/windowed mode."));
        return string.Join(Environment.NewLine,lines);
    }
}
