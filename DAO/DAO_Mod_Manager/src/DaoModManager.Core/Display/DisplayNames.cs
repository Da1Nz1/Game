using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using DaoModManager.Core.Util;

namespace DaoModManager.Core.Display;

public sealed class DisplayNameCatalog
{
    public int SchemaVersion { get; set; } = 1;
    public string Revision { get; set; } = "";
    public List<DisplayNameEntry> Entries { get; set; } = new();

    public static DisplayNameCatalog LoadEmbedded()
    {
        var assembly = Assembly.GetExecutingAssembly();
        var name = "DaoModManager.Core.display-names.json";
        if (!assembly.GetManifestResourceNames().Contains(name, StringComparer.OrdinalIgnoreCase))
            name = assembly.GetManifestResourceNames().FirstOrDefault(n =>
                n.EndsWith("display-names.json", StringComparison.OrdinalIgnoreCase)) ?? "";
        if (name.Length == 0)
        {
            var local = Path.Combine(AppContext.BaseDirectory, "Resources",
                "display-names.json");
            if (File.Exists(local))
                return JsonSerializer.Deserialize<DisplayNameCatalog>(
                           File.ReadAllText(local, System.Text.Encoding.UTF8), JsonDefaults.CamelCase)
                       ?? new DisplayNameCatalog();
            return new DisplayNameCatalog();
        }
        using var stream = assembly.GetManifestResourceStream(name);
        if (stream is null) return new DisplayNameCatalog();
        using var reader = new StreamReader(stream, System.Text.Encoding.UTF8);
        return JsonSerializer.Deserialize<DisplayNameCatalog>(reader.ReadToEnd(), JsonDefaults.CamelCase)
               ?? new DisplayNameCatalog();
    }
}

public sealed class DisplayNameEntry
{
    public string Kind { get; set; } = "";
    public string Key { get; set; } = "";
    public string Zh { get; set; } = "";
    public string En { get; set; } = "";
    public string Note { get; set; } = "";
    public bool Official { get; set; }
    public bool VerifiedOnly { get; set; }
    /// <summary>Longer player-facing explanation shown in details (the short Note is the list category).</summary>
    public string Description { get; set; } = "";
    /// <summary>Public page used to identify the mod.  Display only; never used as install identity.</summary>
    public string Source { get; set; } = "";
    /// <summary>verified / verified-folder / by-name.  by-name means "matched only by name, hash not checked".</summary>
    public string Confidence { get; set; } = "";
    /// <summary>Game-text files (translation).  Shown as protected language content, not as a mod.</summary>
    public bool Language { get; set; }
    public string TermCheck { get; set; } = "";
}

public sealed class DisplayNameResult
{
    public string DisplayName { get; set; } = "";
    public string? OriginalName { get; set; }
    public string? EnglishName { get; set; }
    public string? Uid { get; set; }
    public string? ComponentId { get; set; }
    public string? RecipeId { get; set; }
    public string? PackageName { get; set; }
    public string? AuthorSource { get; set; }
    /// <summary>Catalog/common name retained for search even when a local alias is shown.</summary>
    public string? CatalogName { get; set; }
    public string Match { get; set; } = "fallback";
    public string? Note { get; set; }
    public bool IsOfficial { get; set; }
    public bool IsAlias { get; set; }
    public bool UsedOriginalChinese { get; set; }
    public string? Description { get; set; }
    public string? Source { get; set; }
    public string? Confidence { get; set; }
    public bool IsLanguage { get; set; }
    public string SearchHaystack =>
        string.Join(' ', new[] { DisplayName, CatalogName, OriginalName, EnglishName, Uid, ComponentId,
            RecipeId, PackageName, AuthorSource }.Where(x => !string.IsNullOrWhiteSpace(x)));
}

public sealed class DisplayAliasFile
{
    public int SchemaVersion { get; set; } = 1;
    public Dictionary<string, string> Aliases { get; set; } =
        new(StringComparer.OrdinalIgnoreCase);
}

public sealed class DisplayAliasStore
{
    private readonly string _path;
    private readonly object _gate = new();
    public DisplayAliasStore(string dataRoot)
    {
        _path = Path.Combine(dataRoot, "display-aliases.json");
    }

    public Dictionary<string, string> Load()
    {
        lock (_gate)
        {
            if (!File.Exists(_path)) return new(StringComparer.OrdinalIgnoreCase);
            try
            {
                var file = FileSystemUtil.ReadJson<DisplayAliasFile>(_path);
                return file?.Aliases is null
                    ? new(StringComparer.OrdinalIgnoreCase)
                    : new Dictionary<string, string>(file.Aliases, StringComparer.OrdinalIgnoreCase);
            }
            catch { return new(StringComparer.OrdinalIgnoreCase); }
        }
    }

    public void Set(string identity, string? alias)
    {
        lock (_gate)
        {
            var aliases = Load();
            if (string.IsNullOrWhiteSpace(alias)) aliases.Remove(identity);
            else aliases[identity] = alias.Trim();
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            FileSystemUtil.AtomicJson(_path, new DisplayAliasFile { Aliases = aliases });
        }
    }
}

public sealed partial class DisplayNameService
{
    private readonly DisplayNameCatalog _catalog;
    private readonly DisplayAliasStore _aliases;
    private readonly Dictionary<string, string> _aliasValues;

    public DisplayNameService(string dataRoot, DisplayNameCatalog? catalog = null)
    {
        _catalog = catalog ?? DisplayNameCatalog.LoadEmbedded();
        _aliases = new DisplayAliasStore(dataRoot);
        _aliasValues = _aliases.Load();
    }

    public string Revision => _catalog.Revision;
    public DisplayAliasStore AliasStore => _aliases;

    public DisplayNameResult ResolveAddIn(string uid, string? originalName,
        string? packageName = null, string? fileName = null)
    {
        var identity = "addin:" + uid;
        var entry = Find("addin", uid);
        if (_aliasValues.TryGetValue(identity, out var alias) && !string.IsNullOrWhiteSpace(alias))
            return Make(alias, originalName, uid, packageName, fileName, "local-alias", true, entry);
        if (entry is not null)
            return Make(entry.Zh, originalName, uid, packageName, fileName, "table-addin", false,
                entry, official: entry.Official);
        // Weaker match: the AddIn's own registered name.  Display only; UID stays the identity.
        var byName = string.IsNullOrWhiteSpace(originalName) ? null : Find("addin-name", originalName!.Trim());
        if (byName is not null && !ContainsChinese(originalName))
            return Make(byName.Zh, originalName, uid, packageName, fileName, "table-addin-name", false, byName);
        var fallback = PreferSourceChinese(originalName, fileName);
        return Make(fallback, originalName, uid, packageName, fileName,
            string.IsNullOrWhiteSpace(originalName) ? "filename" : "original",
            false, null);
    }

    /// <summary>
    /// Folders a player copied into packages/core/override by hand have no UID.  They are
    /// matched by a normalised folder name (Nexus download suffixes such as "-2997-1-2"
    /// are ignored).  The match is display-only and is reported as by-name in details.
    /// </summary>
    public DisplayNameResult ResolveOverrideFolder(string folder)
    {
        var identity = "override:" + folder;
        var key = NormalizeFolder(folder);
        var entry = _catalog.Entries.FirstOrDefault(e =>
                        e.Kind.Equals("override-dir", StringComparison.OrdinalIgnoreCase) &&
                        NormalizeFolder(e.Key) == key)
                    ?? _catalog.Entries.FirstOrDefault(e =>
                        e.Kind.Equals("override-dir", StringComparison.OrdinalIgnoreCase) &&
                        StripLoadOrderPrefix(NormalizeFolder(e.Key)) == StripLoadOrderPrefix(key));
        if (_aliasValues.TryGetValue(identity, out var alias) && !string.IsNullOrWhiteSpace(alias))
            return Make(alias, folder, null, null, folder, "local-alias", true, entry);
        if (entry is not null)
            return Make(entry.Zh, folder, null, null, folder, "table-override-dir", false, entry);
        return Make(folder, folder, null, null, folder, "filename", false, null);
    }

    public static string NormalizeFolder(string name)
    {
        var s = name.Trim().ToLowerInvariant();
        s = NexusSuffixRegex().Replace(s, "");
        s = SeparatorRegex().Replace(s, " ").Trim();
        return s;
    }

    private static string StripLoadOrderPrefix(string normalized) =>
        LoadOrderPrefixRegex().Replace(normalized, "");

    public DisplayNameResult ResolveComponent(string componentId, string recipeId,
        string? originalName, string? sourceId = null, string? packageName = null,
        string? fileName = null)
    {
        var entry = Find("component", componentId) ?? Find("recipe", recipeId);
        foreach (var identity in new[] { "component:" + componentId, "recipe:" + recipeId })
        {
            if (_aliasValues.TryGetValue(identity, out var alias) && !string.IsNullOrWhiteSpace(alias))
                return Make(alias, originalName, null, packageName, fileName, "local-alias", true,
                    entry, componentId, recipeId);
        }
        if (entry is not null)
            return Make(entry.Zh, originalName, null, packageName, fileName,
                entry.Kind == "component" ? "table-component" : "table-recipe",
                false, entry, componentId: componentId, recipeId: recipeId);
        const string dazipPrefix = "dazip-";
        if (componentId.StartsWith(dazipPrefix, StringComparison.OrdinalIgnoreCase) &&
            Find("addin", componentId[dazipPrefix.Length..]) is { } addIn)
        {
            var result = ResolveAddIn(addIn.Key, originalName, packageName, fileName);
            result.ComponentId = componentId;
            result.RecipeId = recipeId;
            return result;
        }
        var fallback = PreferSourceChinese(originalName, fileName);
        return Make(fallback, originalName, null, packageName, fileName,
            string.IsNullOrWhiteSpace(originalName) ? "filename" : "original",
            false, null, componentId, recipeId);
    }

    public string? GetAlias(string identity) =>
        _aliasValues.TryGetValue(identity, out var v) ? v : null;

    public void SetAlias(string identity, string? alias)
    {
        _aliases.Set(identity, alias);
        if (string.IsNullOrWhiteSpace(alias)) _aliasValues.Remove(identity);
        else _aliasValues[identity] = alias.Trim();
    }

    public bool IsOfficialUid(string uid) => Find("addin", uid)?.Official == true;

    private DisplayNameEntry? Find(string kind, string key) =>
        _catalog.Entries.FirstOrDefault(e =>
            e.Kind.Equals(kind, StringComparison.OrdinalIgnoreCase) &&
            e.Key.Equals(key, StringComparison.OrdinalIgnoreCase));

    private static DisplayNameResult Make(string display, string? original, string? uid,
        string? package, string? fileName, string match, bool alias, DisplayNameEntry? entry,
        string? componentId = null, string? recipeId = null, bool official = false) => new()
    {
        DisplayName = string.IsNullOrWhiteSpace(display) ? fileName ?? "未命名" : display,
        OriginalName = original,
        EnglishName = entry?.En,
        CatalogName = entry?.Zh,
        Uid = uid,
        ComponentId = componentId,
        RecipeId = recipeId,
        PackageName = package,
        Match = match,
        IsAlias = alias,
        Note = entry?.Note,
        IsOfficial = official || entry?.Official == true,
        Description = string.IsNullOrWhiteSpace(entry?.Description) ? null : entry!.Description,
        Source = string.IsNullOrWhiteSpace(entry?.Source) ? null : entry!.Source,
        Confidence = string.IsNullOrWhiteSpace(entry?.Confidence) ? null : entry!.Confidence,
        IsLanguage = entry?.Language == true,
        UsedOriginalChinese = match == "original" && ContainsChinese(display)
    };

    private static string PreferSourceChinese(string? original, string? fileName)
    {
        if (ContainsChinese(original)) return original!;
        if (!string.IsNullOrWhiteSpace(original)) return original!;
        return fileName ?? "未命名";
    }

    public static bool ContainsChinese(string? text) =>
        !string.IsNullOrWhiteSpace(text) && CjkRegex().IsMatch(text);

    [GeneratedRegex(@"[㐀-䶿一-鿿]")]
    private static partial Regex CjkRegex();

    [GeneratedRegex(@"(-\d+)+$")]
    private static partial Regex NexusSuffixRegex();

    [GeneratedRegex(@"[\s_\-]+")]
    private static partial Regex SeparatorRegex();

    [GeneratedRegex(@"^z+ ")]
    private static partial Regex LoadOrderPrefixRegex();
}
