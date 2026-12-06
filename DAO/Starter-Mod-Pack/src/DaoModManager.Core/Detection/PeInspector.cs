using System.Buffers.Binary;
using DaoModManager.Core.Models;

namespace DaoModManager.Core.Detection;

public static class PeInspector
{
    public const ushort LargeAddressAware = 0x0020;

    public static LafStatus Inspect(string path)
    {
        if (!File.Exists(path))
            return new LafStatus { Status = "unknown", Evidence = "未找到 DAOrigins.exe。" };
        try
        {
            var info = new FileInfo(path);
            string? fileVersion = null, productVersion = null;
            try
            {
                var vi = System.Diagnostics.FileVersionInfo.GetVersionInfo(path);
                fileVersion = string.IsNullOrWhiteSpace(vi.FileVersion) ? null : vi.FileVersion;
                productVersion = string.IsNullOrWhiteSpace(vi.ProductVersion) ? null : vi.ProductVersion;
            }
            catch { }
            var sha = DaoModManager.Core.Util.Hashing.Sha256File(path);
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            Span<byte> header = stackalloc byte[4096];
            var read = fs.Read(header);
            if (read < 64)
                return new LafStatus
                {
                    Status = "unknown", Sha256 = sha, FileVersion = fileVersion,
                    ProductVersion = productVersion, Length = info.Length,
                    Evidence = "PE 文件过短或已截断。"
                };
            if (header[0] != (byte)'M' || header[1] != (byte)'Z')
                return new LafStatus
                {
                    Status = "unknown", Sha256 = sha, FileVersion = fileVersion,
                    ProductVersion = productVersion, Length = info.Length,
                    Evidence = "缺少 MZ 签名。"
                };
            var peOffset = BinaryPrimitives.ReadInt32LittleEndian(header[60..64]);
            if (peOffset < 0 || peOffset + 24 > read)
                return new LafStatus
                {
                    Status = "unknown", Sha256 = sha, FileVersion = fileVersion,
                    ProductVersion = productVersion, Length = info.Length,
                    Evidence = "PE 头偏移无效或文件截断。"
                };
            if (header[peOffset] != (byte)'P' || header[peOffset + 1] != (byte)'E' ||
                header[peOffset + 2] != 0 || header[peOffset + 3] != 0)
                return new LafStatus
                {
                    Status = "unknown", Sha256 = sha, FileVersion = fileVersion,
                    ProductVersion = productVersion, Length = info.Length,
                    Evidence = "缺少 PE\\0\\0 签名。"
                };
            var timestamp = BinaryPrimitives.ReadUInt32LittleEndian(header[(peOffset + 8)..(peOffset + 12)]);
            var characteristics = BinaryPrimitives.ReadUInt16LittleEndian(header[(peOffset + 22)..(peOffset + 24)]);
            var laa = (characteristics & LargeAddressAware) != 0;
            return new LafStatus
            {
                Status = laa ? "set" : "not-set",
                LargeAddressAware = laa,
                Sha256 = sha,
                FileVersion = fileVersion,
                ProductVersion = productVersion,
                PeTimestamp = timestamp,
                BuildId = $"{fileVersion ?? "?"}|{timestamp:X8}|{info.Length}",
                Length = info.Length,
                Evidence = $"COFF Characteristics=0x{characteristics:X4}；0x0020={(laa ? "已设置" : "未设置")}。" +
                           $"版本 {fileVersion ?? "未知"}；构建 {timestamp:X8}；只读检测，不修改 EXE。"
            };
        }
        catch (Exception ex)
        {
            return new LafStatus { Status = "unknown", Evidence = $"无法解析 PE：{ex.Message}" };
        }
    }
}
