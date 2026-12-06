using System.Text;
using System.Xml;
using System.Xml.Linq;
using DaoModManager.Core.Models;
using DaoModManager.Core.Util;

namespace DaoModManager.Core.AddIns;

public sealed class AddInDocument
{
    public XDocument Document { get; }
    public bool FileExisted { get; }
    public byte[]? OriginalBytes { get; }
    public string? Sha256 { get; }
    public List<AddInEntry> Entries { get; }
    public List<string> Warnings { get; } = new();

    private AddInDocument(XDocument doc, bool existed, byte[]? original, IEnumerable<AddInEntry> entries)
    {
        Document = doc;
        FileExisted = existed;
        OriginalBytes = original;
        Sha256 = original is null ? null : Hashing.Sha256Bytes(original);
        Entries = entries.ToList();
    }

    public static AddInDocument Load(string path)
    {
        if (!File.Exists(path))
        {
            var empty = new XDocument(new XDeclaration("1.0", "utf-8", null),
                new XElement("AddInsList"));
            return new AddInDocument(empty, false, null, Array.Empty<AddInEntry>());
        }
        var bytes = File.ReadAllBytes(path);
        if (bytes.Length > 8 * 1024 * 1024)
            throw new InvalidDataException("AddIns.xml 超过 8 MiB，拒绝读取。");
        var doc = SecureXml.Load(bytes);
        var entries = ReadEntries(doc);
        return new AddInDocument(doc, true, bytes, entries);
    }

    public static AddInDocument Parse(byte[] bytes)
    {
        if (bytes.Length > 8 * 1024 * 1024)
            throw new InvalidDataException("AddIns.xml 超过 8 MiB，拒绝读取。");
        var doc = SecureXml.Load(bytes);
        return new AddInDocument(doc, true, bytes, ReadEntries(doc));
    }

    public static List<AddInEntry> ReadEntries(XDocument doc)
    {
        var root = doc.Root ?? throw new InvalidDataException("XML 缺少根节点。");
        var container = root.Name.LocalName == "AddInItem"
            ? root.Parent
            : root.DescendantsAndSelf().FirstOrDefault(e => e.Name.LocalName == "AddInsList")
              ?? (root.Name.LocalName == "AddInsList" ? root : null);
        if (container is null) throw new InvalidDataException("不是有效的 AddInsList XML。");
        var result = new List<AddInEntry>();
        foreach (var item in container.Elements().Where(e => e.Name.LocalName == "AddInItem"))
        {
            var uid = (string?)item.Attribute("UID") ?? "";
            var campaign = (string?)item.Attribute("ExtendedModuleUID") ?? "";
            if (string.IsNullOrWhiteSpace(uid))
            {
                result.Add(new AddInEntry
                {
                    Key = new AddInKey("", campaign), Name = (string?)item.Attribute("Name") ?? "",
                    Enabled = IsEnabled(item), Error = "AddInItem 缺少 UID，保留原节点。"
                });
                continue;
            }
            result.Add(new AddInEntry
            {
                Key = new AddInKey(uid, campaign),
                Name = (string?)item.Attribute("Name") ?? "",
                Enabled = IsEnabled(item),
                State = (string?)item.Attribute("State"),
                Priority = (string?)item.Attribute("Priority"),
                Format = (string?)item.Attribute("Format"),
                RegistrationXml = item.ToString(SaveOptions.DisableFormatting),
                SourceUid = uid
            });
        }
        return result;
    }

    public static bool IsEnabled(XElement item)
    {
        var v = ((string?)item.Attribute("Enabled"))?.Trim();
        return v is "1" or "true" or "True" or "TRUE" or "yes" or "on";
    }

    public AddInEntry? Find(AddInKey key, bool throwOnDuplicate = true)
    {
        var matches = Entries.Where(e => e.Key.Equals(key)).ToList();
        if (matches.Count > 1 && throwOnDuplicate)
            throw new InvalidDataException($"AddIns.xml 中复合键重复：{key.Display}");
        return matches.FirstOrDefault();
    }

    public XElement? FindElement(AddInKey key, bool throwOnDuplicate = false)
    {
        var root = Document.Root ?? throw new InvalidDataException("XML 缺少根节点。");
        var container = root.Name.LocalName == "AddInsList"
            ? root
            : root.DescendantsAndSelf().FirstOrDefault(e => e.Name.LocalName == "AddInsList")
              ?? (root.Name.LocalName == "AddInItem" ? root.Parent : null);
        if (container is null) return null;
        var matches = container.Elements().Where(e => e.Name.LocalName == "AddInItem" &&
            string.Equals((string?)e.Attribute("UID") ?? "", key.Uid, StringComparison.OrdinalIgnoreCase) &&
            string.Equals((string?)e.Attribute("ExtendedModuleUID") ?? "", key.ExtendedModuleUid,
                StringComparison.OrdinalIgnoreCase)).ToList();
        if (matches.Count > 1 && throwOnDuplicate)
            throw new InvalidDataException($"AddIns.xml 中复合键重复：{key.Display}");
        return matches.FirstOrDefault();
    }

    public byte[] Project(IReadOnlyList<XmlOperation> operations, out string? beforeSha, out bool changed)
    {
        beforeSha = Sha256;
        changed = false;
        var wanted = operations.Where(o => o.AfterExists || o.BeforeExists).ToList();
        if (wanted.Count == 0) return OriginalBytes ?? SecureXml.Serialize(Document);
        var clone = OriginalBytes is not null
            ? SecureXml.Load(OriginalBytes)
            : new XDocument(new XDeclaration("1.0", "utf-8", null), new XElement("AddInsList"));
        var root = clone.Root!;
        var container = root.Name.LocalName == "AddInsList"
            ? root
            : root.DescendantsAndSelf().FirstOrDefault(e => e.Name.LocalName == "AddInsList")
              ?? (root.Name.LocalName == "AddInItem" ? root.Parent : null);
        if (container is null)
            throw new InvalidDataException("目标 AddIns.xml 结构未知，拒绝修改。");

        foreach (var op in wanted)
        {
            var matches = container.Elements().Where(e => e.Name.LocalName == "AddInItem" &&
                string.Equals((string?)e.Attribute("UID") ?? "", op.Key.Uid, StringComparison.OrdinalIgnoreCase) &&
                string.Equals((string?)e.Attribute("ExtendedModuleUID") ?? "", op.Key.ExtendedModuleUid,
                    StringComparison.OrdinalIgnoreCase)).ToList();
            if (matches.Count > 1)
                throw new InvalidDataException($"AddIns.xml 中复合键重复，需人工处理：{op.Key.Display}");
            var item = matches.FirstOrDefault();

            if (op.AfterExists)
            {
                if (item is null)
                {
                    if (string.IsNullOrWhiteSpace(op.RegistrationXml))
                        throw new InvalidDataException($"缺少注册节点：{op.Key.Display}");
                    var parsed = SecureXml.Parse(op.RegistrationXml);
                    if (parsed.Root is null || parsed.Root.Name.LocalName != "AddInItem")
                        throw new InvalidDataException("注册数据不是 AddInItem。");
                    item = new XElement(parsed.Root);
                    item.SetAttributeValue("UID", op.Key.Uid);
                    item.SetAttributeValue("ExtendedModuleUID", op.Key.ExtendedModuleUid);
                    item.SetAttributeValue("Enabled", op.AfterEnabled ? "1" : "0");
                    container.Add(item);
                    changed = true;
                }
                else
                {
                    var before = IsEnabled(item);
                    if (before != op.AfterEnabled)
                    {
                        item.SetAttributeValue("Enabled", op.AfterEnabled ? "1" : "0");
                        changed = true;
                    }
                }
            }
            else if (item is not null && op.BeforeExists)
            {
                // Removal is only used by an explicit transactional undo; it never touches
                // entries outside the composite key selected by the plan.
                item.Remove();
                changed = true;
            }
        }

        if (!changed && OriginalBytes is not null) return OriginalBytes;
        var bom = OriginalBytes is { Length: >= 3 } b && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF;
        return SecureXml.Serialize(clone, bom);
    }

    public static XElement BuildAddInItem(AddInRegistration registration)
    {
        XElement item;
        if (!string.IsNullOrWhiteSpace(registration.RegistrationXml))
        {
            var parsed = SecureXml.Parse(registration.RegistrationXml);
            item = new XElement(parsed.Root ?? throw new InvalidDataException("注册节点为空。"));
        }
        else
        {
            item = new XElement("AddInItem",
                new XAttribute("UID", registration.Key.Uid),
                new XAttribute("ExtendedModuleUID", registration.Key.ExtendedModuleUid),
                new XAttribute("Name", registration.Name),
                new XAttribute("Priority", registration.Priority ?? "100"),
                new XAttribute("Enabled", registration.Enabled ? "1" : "0"),
                new XAttribute("State", registration.State ?? "2"),
                new XAttribute("Format", registration.Format ?? "1"),
                new XElement("Title", registration.Name));
        }
        item.SetAttributeValue("UID", registration.Key.Uid);
        item.SetAttributeValue("ExtendedModuleUID", registration.Key.ExtendedModuleUid);
        item.SetAttributeValue("Enabled", registration.Enabled ? "1" : "0");
        return item;
    }

    public static (bool Exists, bool Enabled, string? Xml) ProjectEntryState(
        AddInDocument doc, AddInKey key)
    {
        var entry = doc.Find(key, throwOnDuplicate: true);
        return entry is null ? (false, false, null) : (true, entry.Enabled, entry.RegistrationXml);
    }
}
