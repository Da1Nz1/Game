using System.Buffers.Binary;
using System.Text;
using DaoModManager.Core.Models;
using DaoModManager.Core.Util;

namespace DaoModManager.Core.Planning;

// The original resource never leaves the player's machine. Pin input and output
// per resource. A different game build must never inherit offsets by filename.
// 《觉醒》部分是附加项：不能处理时只跳过它并说明，不能挡住其余模组的安装。
public static class AwakeningSupport
{
    public const string PackHash = "6899d8b907a31994058c40af02de170d3069f574c201c1213d9852b7abc84ac8";
    private static readonly (string Name, int Site, string Original, string Result)[] Rules =
    [
        ("gxa_aoe_instant.ncs",42107,"bff302350af5cc140b5263732d8a76661a083853e34dd4d92e185923710ba594","1e3327bd4fb248a950d6455a1b395d0c131b7481767a0f871f86ea0acbc3145f"),
        ("gxa_cone.ncs",36254,"7a56032b87218cb181dd442cbd174c93b16017e8a3aafc898aaf2be74ca1ec26","1ec35928960cf47861a8686b10b455ec79970e157bc4e15b413430a1c050fb7b"),
        ("gxa_modal.ncs",45927,"0bcc74576b8d8d79daaee702c1f27d1fae800f5454f4072e089a4feff9cd9454","a50460bc3b4ca1aeb99504559166aac65f82470f2e286b244f58b33e8525b1bb"),
        ("gxa_singletarget.ncs",39113,"45e0b16a54af0698ba698ccc3967700793bba46b86c629c7ee578b439545c707","ad80730bd27029d2571c08ae92c427a0dff9c5de6254a1b365a11b24737efa3e")
    ];
    public const string Prefix="packages/core_ep1/override/z-no-friendly-fire/";
    public static bool Recognized(string target,string? digest) => Rules.Any(rule =>
        target.Equals(Prefix+rule.Name,StringComparison.OrdinalIgnoreCase) && rule.Result==digest);

    public static List<(string Path,SourceFileMapping Mapping)> Prepare(AppProfile p, DeploymentPlan plan)
    {
        var erf = Path.Combine(p.GameRoot,"packages","core_ep1","data","designerscripts.erf");
        try { _=File.GetAttributes(erf); }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            plan.Notes.Add("未发现《觉醒》核心资源，仅部署基础无友伤。");
            return [];
        }
        catch(Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            plan.Notes.Add("无法读取《觉醒》资源，本次跳过《觉醒》部分，其余照常安装（包括本篇无友伤）。");
            return [];
        }
        try
        {
            foreach(var root in new[]{p.UserRoot,p.GameRoot})
            foreach(var branch in new[]{"core","core_ep1"})
            {
                var folder=Path.Combine(root,"packages",branch,"override");
                if(!Directory.Exists(folder))continue;
                Security.SafePath.EnsureNoEscapingReparsePoint(root,folder);
                var dirs=new Stack<string>();dirs.Push(folder);
                int scanned=0;
                while(dirs.TryPop(out var dir))
                foreach(var entry in Directory.EnumerateFileSystemEntries(dir))
                {
                    if(++scanned>250000)throw new InvalidDataException();
                    var attr=File.GetAttributes(entry);
                    if((attr&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException();
                    if((attr&FileAttributes.Directory)!=0){dirs.Push(entry);continue;}
                    var file=Path.GetFileName(entry);
                    if(!Rules.Any(r=>r.Name.Equals(file,StringComparison.OrdinalIgnoreCase)) &&
                       !file.Equals("gxa_aoe_duration.ncs",StringComparison.OrdinalIgnoreCase))continue;
                    var rel=Path.GetRelativePath(root,entry).Replace('\\','/');
                    if(root==p.UserRoot && rel.Equals(Prefix+file,StringComparison.OrdinalIgnoreCase) &&
                       !file.Equals("gxa_aoe_duration.ncs",StringComparison.OrdinalIgnoreCase)) continue;
                    plan.Notes.Add("已有同名的《觉醒》脚本，本次跳过无友伤的《觉醒》部分，其余照常安装。同名文件："+rel);
                    return [];
                }
            }
            using var fs = File.OpenRead(erf);
            if (fs.Length is < 32 or > 16777216) throw new InvalidDataException();
            var data = new byte[(int)fs.Length];
            fs.ReadExactly(data);
            if (Encoding.Unicode.GetString(data,0,16)!="ERF V2.0") throw new InvalidDataException();
            int Read(int pos) => BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(pos,4));
            var count = Read(16);
            if (count < 1 || count > (data.Length-32)/72) throw new InvalidDataException();
            var entries = new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
            for (var i=0;i<count;i++)
            {
                int pos=32+i*72;
                if (!entries.TryAdd(Encoding.Unicode.GetString(data,pos,64).TrimEnd('\0'),pos+64))
                    throw new InvalidDataException();
            }
            var result = new List<(string,SourceFileMapping)>();
            var cache = Path.Combine(AppPaths.CacheRoot(p.DataRoot),"awakening");
            Security.SafePath.EnsureNoEscapingReparsePoint(p.DataRoot,cache);
            Directory.CreateDirectory(cache);
            foreach (var (name,site,input,output) in Rules)
            {
                if (!entries.TryGetValue(name,out var pos)) throw new InvalidDataException();
                int offset=Read(pos), size=Read(pos+4);
                if (offset < 32+72*count || size<site+6 || size>data.Length-offset) throw new InvalidDataException();
                var script=data.AsSpan(offset,size).ToArray();
                if (Hashing.Sha256Bytes(script)!=input || script[site]!=0x1f) throw new InvalidDataException();
                // Same no-friendly-damage branch as the base add-on. Preserve stack depth.
                new byte[]{0x1b,0,255,255,255,252}.CopyTo(script,site);
                if (Hashing.Sha256Bytes(script)!=output) throw new InvalidDataException();
                var path=Path.Combine(cache,output+".bin");
                if (!File.Exists(path) || Hashing.Sha256File(path)!=output)
                    FileSystemUtil.AtomicWriteAllBytes(path,script);
                result.Add((path,new SourceFileMapping { Root=RootKind.User, Length=script.Length,
                    Sha256=output,RelativeTarget=Prefix+name }));
            }
            plan.Notes.Add("《觉醒》无友伤扩展（测试）已在本机核对并生成 4 份脚本。仅处理伤害判定，控制效果可能保留。");
            return result;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or Security.PathSafetyException)
        {
            plan.Notes.Add("《觉醒》脚本版本不同，本次跳过无友伤的《觉醒》部分，其余照常安装（包括本篇无友伤）。");
            return [];
        }
    }
}
