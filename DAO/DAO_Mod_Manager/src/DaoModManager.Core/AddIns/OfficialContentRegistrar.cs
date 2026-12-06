using System.Text;
using System.Text.RegularExpressions;
using DaoModManager.Core.Models;

namespace DaoModManager.Core.AddIns;

/// <summary>
/// 官方 DLC / 赠品登记修复。
/// Steam 终极版首次安装时，官方更新程序会把游戏目录 addins\*\manifest.xml 与 Offers\*\manifest.xml
/// 里的登记条目写进文档目录的 Settings\AddIns.xml 与 Settings\offers.xml。玩家删掉文档目录后这份登记就没了，
/// DLC 文件还在但游戏不加载，旧存档会提示“需要以下内容”。
/// 这里只做同样的事：读游戏自带的官方 manifest（BioWare="1"），把缺的条目原样补进去；
/// 已有条目与玩家模组一律不动，修改前备份。
/// </summary>
public sealed class OfficialContentRegistrar
{
    public sealed record Entry(string Uid, string Title, string Xml, bool IsOffer);

    public sealed class Status
    {
        public List<Entry> MissingAddIns { get; } = new();
        public List<Entry> MissingOffers { get; } = new();
        public int OfficialAddIns { get; set; }
        public int OfficialOffers { get; set; }
        public int MissingCount => MissingAddIns.Count + MissingOffers.Count;
    }

    public sealed class Result
    {
        public bool Success { get; set; }
        public int AddedAddIns { get; set; }
        public int AddedOffers { get; set; }
        public List<string> Backups { get; } = new();
        public string Message { get; set; } = "";
    }

    public static string AddInsPath(string userRoot) => Path.Combine(userRoot, "Settings", "AddIns.xml");
    public static string OffersPath(string userRoot) => Path.Combine(userRoot, "Settings", "offers.xml");

    public Status Check(AppProfile profile)
    {
        var status = new Status();
        var addIns = ReadOfficial(Path.Combine(profile.GameRoot, "addins"), "AddInItem", false);
        var offers = ReadOfficial(Path.Combine(profile.GameRoot, "Offers"), "OfferItem", true);
        status.OfficialAddIns = addIns.Count;
        status.OfficialOffers = offers.Count;
        var haveAddIns = RegisteredUids(AddInsPath(profile.UserRoot), "AddInItem");
        var haveOffers = RegisteredUids(OffersPath(profile.UserRoot), "OfferItem");
        status.MissingAddIns.AddRange(addIns.Where(e => !haveAddIns.Contains(e.Uid)));
        status.MissingOffers.AddRange(offers.Where(e => !haveOffers.Contains(e.Uid)));
        return status;
    }

    public Result Register(AppProfile profile, string dataRoot)
    {
        var result = new Result();
        var status = Check(profile);
        if (status.MissingCount == 0)
        {
            result.Success = true;
            result.Message = "官方内容都已登记，无需修改。";
            return result;
        }
        var backupDir = Path.Combine(dataRoot, "registration-backups", DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        if (status.MissingAddIns.Count > 0)
        {
            result.AddedAddIns = Insert(AddInsPath(profile.UserRoot), "AddInsList",
                "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n<!--   AddIn information -->\r\n<AddInsList>\r\n</AddInsList>\r\n",
                status.MissingAddIns, backupDir, result.Backups);
        }
        if (status.MissingOffers.Count > 0)
        {
            result.AddedOffers = Insert(OffersPath(profile.UserRoot), "OfferList",
                "<?xml version=\"1.0\" encoding=\"UTF-8\" ?>\r\n<OfferList>\r\n</OfferList>\r\n",
                status.MissingOffers, backupDir, result.Backups);
        }
        result.Success = true;
        result.Message = $"已登记 {result.AddedAddIns} 个官方 DLC、{result.AddedOffers} 个官方赠品。" +
                         (result.Backups.Count > 0 ? "原文件已备份。" : "");
        return result;
    }

    private static int Insert(string path, string rootName, string emptyDocument, List<Entry> entries,
        string backupDir, List<string> backups)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string text;
        var bom = true;
        if (File.Exists(path))
        {
            Directory.CreateDirectory(backupDir);
            var backup = Path.Combine(backupDir, Path.GetFileName(path));
            File.Copy(path, backup, overwrite: true);
            backups.Add(backup);
            var bytes = File.ReadAllBytes(path);
            bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
            text = Encoding.UTF8.GetString(bytes, bom ? 3 : 0, bytes.Length - (bom ? 3 : 0));
            if (!Regex.IsMatch(text, "</" + rootName + "\\s*>", RegexOptions.IgnoreCase))
            {
                // 自闭合或空文件：换成标准的空列表再插入。
                text = Regex.IsMatch(text, "<" + rootName + "\\s*/>", RegexOptions.IgnoreCase)
                    ? Regex.Replace(text, "<" + rootName + "\\s*/>", "<" + rootName + ">\r\n</" + rootName + ">",
                        RegexOptions.IgnoreCase)
                    : emptyDocument;
            }
        }
        else
        {
            text = emptyDocument;
        }
        // 官方条目放在列表最前面：模组条目常常“扩展”某个 DLC 战役（ExtendedModuleUID=DAO_PRC_…），
        // 如果模组条目排在它要扩展的 DLC 前面，游戏会认为该模组不可用，旧存档报“缺少某模组”。
        var open = Regex.Match(text, "<" + rootName + "\\b[^>]*>", RegexOptions.IgnoreCase);
        var newline = text.Contains("\r\n") ? "\r\n" : "\n";
        var insert = newline + string.Concat(entries.Select(e => "  " + e.Xml.Trim() + newline));
        var at = open.Index + open.Length;
        text = text[..at] + insert + text[at..];
        // 写之前确认仍是合法 XML，避免把玩家的登记文件写坏。
        System.Xml.Linq.XDocument.Parse(text);
        var temp = path + ".tmp";
        File.WriteAllBytes(temp, (bom ? Encoding.UTF8.GetPreamble() : Array.Empty<byte>())
            .Concat(Encoding.UTF8.GetBytes(text)).ToArray());
        File.Move(temp, path, overwrite: true);
        return entries.Count;
    }

    private static List<Entry> ReadOfficial(string root, string element, bool isOffer)
    {
        var list = new List<Entry>();
        if (!Directory.Exists(root)) return list;
        foreach (var dir in Directory.EnumerateDirectories(root).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
        {
            var manifest = Directory.EnumerateFiles(dir, "*.xml")
                .FirstOrDefault(f => Path.GetFileName(f).Equals("manifest.xml", StringComparison.OrdinalIgnoreCase));
            if (manifest is null) continue;
            string text;
            try { text = File.ReadAllText(manifest); } catch { continue; }
            foreach (Match m in Regex.Matches(text, "<" + element + "\\b[^>]*>.*?</" + element + ">",
                         RegexOptions.Singleline))
            {
                var open = Regex.Match(m.Value, "^<" + element + "\\b[^>]*>").Value;
                if (!Regex.IsMatch(open, "\\sBioWare=\"1\"")) continue; // 只认官方内容
                var uid = Regex.Match(open, "\\sUID=\"([^\"]+)\"").Groups[1].Value;
                if (uid.Length == 0 || list.Any(e => e.Uid.Equals(uid, StringComparison.OrdinalIgnoreCase))) continue;
                var title = Regex.Match(m.Value, "<Title\\s+DefaultText=\"([^\"]*)\"").Groups[1].Value;
                list.Add(new Entry(uid, title.Length > 0 ? title : uid, m.Value, isOffer));
            }
        }
        return list;
    }

    private static HashSet<string> RegisteredUids(string path, string element)
    {
        var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!File.Exists(path)) return set;
        string text;
        try { text = File.ReadAllText(path); } catch { return set; }
        foreach (Match m in Regex.Matches(text, "<" + element + "\\b[^>]*?\\sUID=\"([^\"]+)\""))
            set.Add(m.Groups[1].Value);
        return set;
    }
}
