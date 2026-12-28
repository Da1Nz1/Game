using System.Buffers.Binary;
using System.Text;
using DaoModManager.Core.Models;

namespace DaoModManager.Core.Detection;

// Read only the declared root ADIN list, never search free text or infer a
// dependency from a plot variable. Refuse unknown layouts rather than guessing.
public static class SaveAddIns
{
    public sealed record Match(string Uid, int Records, string Status);
    public static List<Match> Read(string path, InventorySnapshot inventory)
    {
        if (!Path.GetExtension(path).Equals(".das",StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("请选择 .das 存档副本。");
        using var stream = new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        if (stream.Length is < 44 or > 67108864) throw new InvalidDataException("存档大小不支持。");
        var bytes=new byte[(int)stream.Length];
        stream.ReadExactly(bytes);
        return Parse(bytes,inventory);
    }
    public static List<Match> Parse(byte[] b,InventorySnapshot inventory)
    {
        static InvalidDataException Bad() => new("无法核对存档结构，请检查版本与文件完整性。");
        if (b.Length < 44 || !b.AsSpan(0,20).SequenceEqual("GFF V4.0PC  SAVEV1.1"u8)) throw Bad();
        uint U(int i) => (uint)i <= b.Length-4 ? BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(i,4)) : throw Bad();
        int At(long i, long length) => i >= 0 && length >= 0 && i+length <= b.Length ? (int)i : throw Bad();
        var count=U(20);
        int data=At(U(24),4);
        if (count is 0 or > 4096 || 28L+16*count>data) throw Bad();
        (uint type,int offset) Field(int index, uint id)
        {
            if ((uint)index>=count) throw Bad();
            int entry=28+index*16;
            var fields=U(entry+4);
            if (fields>4096 || U(entry+8)+12L*fields>data) throw Bad();
            int first=At(U(entry+8),12L*fields);
            for(int i=0;i<fields;i++)
            {
                int field=first+12*i;
                if(U(field)!=id) continue;
                if(U(field+8)+4L>U(entry+12)) throw Bad();
                return (U(field+4),At(U(field+8),4));
            }
            throw Bad();
        }
        var root=Field(0,16006);
        if ((root.type>>16)!=0xc000) throw Bad();
        int kind=(int)(root.type&65535);
        if(kind>=count || !b.AsSpan(28+16*kind,4).SequenceEqual("ADIN"u8)) throw Bad();
        int stride=At(U(40+16*kind),0);
        var uid=Field(kind,16420);
        if(uid.type!=14 || stride<4 || stride>4096) throw Bad();
        var pointer=U(At((long)data+root.offset,4));
        if(pointer==uint.MaxValue) return [];
        int list=At((long)data+pointer,4);
        var n=U(list);
        if(n>4096) throw Bad();
        At(list+4,(long)n*stride);
        var ids=new List<string>();
        for(int i=0;i<n;i++)
        {
            int pos=At(data+(long)U(list+4+i*stride+uid.offset),4);
            uint chars=U(pos);
            if(chars<2 || chars>257) throw Bad();
            At(pos+4,chars*2);
            var id=Encoding.Unicode.GetString(b,pos+4,(int)chars*2);
            if(!id.EndsWith('\0')|| id[..^1].Any(c=>char.IsControl(c)||c=='\ufffd')) throw Bad();
            ids.Add(id[..^1]);
        }
        return ids.GroupBy(x=>x,StringComparer.OrdinalIgnoreCase).Select(group=>{
            var entries=inventory.AddIns.Where(e=>e.Key.Uid.Equals(group.Key,StringComparison.OrdinalIgnoreCase)).ToList();
            var status=entries.Count==0 ? "未登记" :
                entries.All(x=>!x.Enabled) ? "已停用" :
                entries.Any(x=>x.Enabled && !x.FilesPresent) ? "文件待核对" :
                entries.Any(x=>!x.Enabled) || entries.Count<group.Count() ? "战役待核对" : "已检测";
            return new Match(group.Key,group.Count(),status);
        }).OrderBy(x=>x.Uid,StringComparer.OrdinalIgnoreCase).ToList();
    }
}
