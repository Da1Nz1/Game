using System.Buffers.Binary;

namespace DaoModManager.Core.Auxiliary;

public sealed record FtgSizes(int Subtitles, int Responses, bool SubtitlesAtBottom);

/// <summary>只读解析 FTG_UIMod_ConvDefaults.GDA 里玩家自定义的对白字号；读不懂时返回 null。</summary>
public static class FtgSettingsReader
{
    // 列名的 CRC32（小写 UTF-16LE），GDA 文件里只存这个数。
    private const uint IdColumn = 1727777078, SubtitlesColumn = 3018732343,
        ResponsesColumn = 107468824, BottomColumn = 2262853325;
    private const int UserRow = 3;

    public static FtgSizes? Read(string path)
    {
        try { return File.Exists(path) ? Parse(File.ReadAllBytes(path)) : null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or OverflowException)
        {
            return null;
        }
    }

    public static FtgSizes? Parse(byte[] data)
    {
        if (data.Length < 28 || !data.AsSpan(0, 8).SequenceEqual("GFF V4.0"u8)) return null;
        int U32(long at) => checked((int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(checked((int)at), 4)));
        uint Raw(long at) => BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(checked((int)at), 4));
        int U16(long at) => BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(checked((int)at), 2));
        var structs = U32(20);
        var body = U32(24);
        if (structs is < 3 or > 64) return null;
        string Name(int i) => System.Text.Encoding.ASCII.GetString(data, 28 + 16 * i, 4);
        (int Count, int Fields, int Size) Struct(int i) => (U32(28 + 16 * i + 4), U32(28 + 16 * i + 8), U32(28 + 16 * i + 12));

        (long At, int Count, int Struct) List(string name)
        {
            var top = Struct(0);
            for (var f = 0; f < top.Count; f++)
            {
                var type = U16(top.Fields + 12L * f + 4);
                if (type >= structs || Name(type) != name) continue;
                var pointer = Raw(body + (long)U32(top.Fields + 12L * f + 8));
                if (pointer == uint.MaxValue) break;
                return (body + (long)pointer + 4, U32(body + (long)pointer), type);
            }
            return (0, 0, 0);
        }

        var columns = List("colm");
        var rows = List("rows");
        if (columns.Count is 0 or > 256 || rows.Count is 0 or > 4096) return null;
        var index = new Dictionary<uint, int>();
        for (var i = 0; i < columns.Count; i++) index[Raw(columns.At + (long)i * Struct(columns.Struct).Size)] = i;
        if (!index.ContainsKey(IdColumn) || !index.ContainsKey(SubtitlesColumn) ||
            !index.ContainsKey(ResponsesColumn) || !index.ContainsKey(BottomColumn)) return null;
        var row = Struct(rows.Struct);
        int Cell(int r, uint column)
        {
            var field = row.Fields + 12L * index[column];
            var at = rows.At + (long)r * row.Size + U32(field + 8);
            return U16(field + 4) switch { 0 or 1 => data[at], 2 or 3 => U16(at), _ => U32(at) };
        }
        for (var r = 0; r < rows.Count; r++)
            if (Cell(r, IdColumn) == UserRow)
                return new FtgSizes(Cell(r, SubtitlesColumn), Cell(r, ResponsesColumn), Cell(r, BottomColumn) != 0);
        return null;
    }
}
