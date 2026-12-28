using System.Xml.Linq;
using DaoModManager.Core.AddIns;
using DaoModManager.Core.Archives;
using DaoModManager.Core.Models;
using DaoModManager.Core.Security;
using DaoModManager.Core.Util;

namespace DaoModManager.Core.Sources;

public sealed class SourceInspector
{
    private static readonly HashSet<string> ExecutableExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".dll", ".asi", ".msi", ".bat", ".cmd", ".ps1", ".vbs", ".js", ".scr", ".com", ".lnk"
    };

    private static readonly HashSet<string> LanguageNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "core_en-us.tlk", "core_cn.tlk", "fonts_en-us.gfx", "fonts_cn.gfx"
    };

    private readonly string _dataRoot;

    public SourceInspector(string dataRoot) => _dataRoot = dataRoot;

    public async Task<SourcePackage> InspectAsync(string path, string? sevenZipPath,
        IProgress<ProgressEvent>? progress = null, CancellationToken ct = default)
    {
        var full = Path.GetFullPath(path);
        if (!Directory.Exists(full) && !File.Exists(full))
            throw new FileNotFoundException("源文件或目录不存在。", full);
        var package = new SourcePackage
        {
            DisplayName = Path.GetFileNameWithoutExtension(full.TrimEnd('\\', '/')),
            SourcePath = full,
            Format = ArchiveService.DetectFormat(full),
            IsFolder = Directory.Exists(full)
        };
        if (package.Format == SourceFormat.Unknown)
            throw new ArchiveToolException("ARCHIVE_UNSUPPORTED", "无法识别该文件格式。");
        package.SourceSha256 = package.IsFolder
            ? FolderHash(full)
            : await Hashing.Sha256FileAsync(full, ct).ConfigureAwait(false);
        package.SourceId = "src-" + package.SourceSha256[..12];

        await using var scope = new ArchiveScope(ArchiveService.Open(full, sevenZipPath));
        var source = scope.Source;
        package.Archive = null;
        package.ArchiveEntries = source.Members.Select(m => m.Path).ToList();
        package.TotalBytes = source.Members.Sum(m => m.Length);
        var hashes = await ArchiveService.HashMembersAsync(source,
            Path.Combine(_dataRoot, "cache"), progress, ct).ConfigureAwait(false);
        await AnalyzeStructureAsync(package, source, hashes, ct).ConfigureAwait(false);
        AddIntraPackageConflicts(package);
        return package;
    }

    private static string FolderHash(string root)
    {
        SafePath.EnsureNoReparsePointsInTree(root);
        var paths = Directory.EnumerateFiles(root, "*", new EnumerationOptions
        {
            RecurseSubdirectories = true, AttributesToSkip = 0, IgnoreInaccessible = false
        }).Select(p => SafePath.RelativeToRoot(root, p)).ToList();
        return Hashing.FolderManifestHash(root, paths);
    }

    private sealed class ArchiveScope : IAsyncDisposable
    {
        public ArchiveSource Source { get; }
        public ArchiveScope(ArchiveSource source) => Source = source;
        public ValueTask DisposeAsync() { Source.Dispose(); return ValueTask.CompletedTask; }
    }

    private async Task AnalyzeStructureAsync(SourcePackage package, ArchiveSource source,
        Dictionary<string, (long Length, string Sha256)> hashes, CancellationToken ct)
    {
        var normalized = new Dictionary<string, (long Length, string Sha256)>(StringComparer.OrdinalIgnoreCase);
        foreach (var kv in hashes)
            normalized[SafePath.ValidateRelative(kv.Key)] = kv.Value;

        XDocument? manifest = null;
        string? manifestError = null;
        if (normalized.ContainsKey("Manifest.xml"))
        {
            try
            {
                await using var ms = source.OpenRead("Manifest.xml");
                using var copy = new MemoryStream();
                await ms.CopyToAsync(copy, ct).ConfigureAwait(false);
                if (copy.Length > 4 * 1024 * 1024)
                    throw new InvalidDataException("Manifest.xml 超过 4 MiB。");
                manifest = SecureXml.Load(copy.ToArray());
            }
            catch (Exception ex)
            {
                manifestError = $"这个模组包里的清单文件（Manifest.xml）已损坏，无法安装。请重新下载，或换一个版本。（技术细节：{ex.Message}）";
            }
        }

        if (manifest is not null && manifest.Root?.Name.LocalName == "Manifest")
        {
            AnalyzeDazip(package, normalized, manifest, manifestError);
            return;
        }
        if (manifest is not null && manifest.Root?.Name.LocalName == "OverrideList")
        {
            AnalyzeLegacyOverride(package, normalized, manifest);
            return;
        }
        if (package.Format is SourceFormat.Dazip or SourceFormat.LegacyOverride)
        {
            package.Blockers.Add(new PlanBlocker
            {
                Code = "ARCHIVE_UNSUPPORTED",
                Message = manifestError ?? "这个模组包缺少清单文件（Manifest.xml），管理器不知道该装到哪里，所以没有安装。请确认下载完整，或查看作者说明是否需要手动安装。",
                Details = "没有构建安装计划；未写入任何文件。"
            });
            return;
        }
        if (!string.IsNullOrEmpty(manifestError))
            package.Warnings.Add(manifestError);

        if (TryAnalyzeDafix(package, normalized)) return;
        if (TryAnalyzeTactics(package, normalized)) return;
        if (TryAnalyzeTianmiao(package, normalized)) return;
        if (TryAnalyzeThreeDm(package, normalized)) return;
        AnalyzeGeneric(package, normalized);
    }

    private static void AnalyzeDazip(SourcePackage package, Dictionary<string, (long, string)> files,
        XDocument manifest, string? manifestError)
    {
        package.Format = SourceFormat.Dazip;
        var root = manifest.Root!;
        var type = (string?)root.Attribute("Type") ?? "";
        if (!string.Equals(type, "AddIn", StringComparison.OrdinalIgnoreCase))
        {
            package.Blockers.Add(new PlanBlocker
            {
                Code = "ARCHIVE_UNSUPPORTED",
                Message = $"DAZIP 类型“{type}”不受普通安装支持。Offer/补丁包必须人工确认。",
                Details = manifestError
            });
            return;
        }
        var addInList = root.Elements().FirstOrDefault(e => e.Name.LocalName == "AddInsList")
                        ?? root.Descendants().FirstOrDefault(e => e.Name.LocalName == "AddInsList");
        if (addInList is null)
        {
            package.Blockers.Add(new PlanBlocker
            {
                Code = "ARCHIVE_UNSUPPORTED",
                Message = "Manifest[@Type=AddIn] 中缺少 AddInsList。"
            });
            return;
        }
        var registrations = new List<AddInRegistration>();
        var uids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in addInList.Elements().Where(e => e.Name.LocalName == "AddInItem"))
        {
            var uid = ((string?)item.Attribute("UID"))?.Trim() ?? "";
            var campaign = (string?)item.Attribute("ExtendedModuleUID") ?? "";
            if (uid.Length == 0)
            {
                package.Blockers.Add(new PlanBlocker
                {
                    Code = "PLAN_UNSUPPORTED_MANIFEST",
                    Message = "Manifest 中存在缺少 UID 的 AddInItem，拒绝猜测。"
                });
                continue;
            }
            uids.Add(uid);
            var key = new AddInKey(uid, campaign);
            if (registrations.Any(r => r.Key.Equals(key)))
            {
                package.Blockers.Add(new PlanBlocker
                {
                    Code = "PLAN_UNSUPPORTED_MANIFEST",
                    Message = $"Manifest 中复合键重复：{key.Display}"
                });
                continue;
            }
            registrations.Add(new AddInRegistration
            {
                Key = key,
                Name = (string?)item.Attribute("Name") ?? uid,
                Enabled = AddInDocument.IsEnabled(item),
                State = (string?)item.Attribute("State"),
                Priority = (string?)item.Attribute("Priority"),
                Format = (string?)item.Attribute("Format"),
                RegistrationXml = item.ToString(SaveOptions.DisableFormatting),
                SourceId = package.SourceId
            });
        }
        if (registrations.Count == 0)
        {
            package.Blockers.Add(new PlanBlocker
            {
                Code = "PLAN_UNSUPPORTED_MANIFEST",
                Message = "DAZIP 未声明任何 AddInItem。"
            });
            return;
        }

        var mappings = new List<SourceFileMapping>();
        foreach (var kv in files)
        {
            if (string.Equals(kv.Key, "Manifest.xml", StringComparison.OrdinalIgnoreCase)) continue;
            if (!kv.Key.StartsWith("Contents/", StringComparison.OrdinalIgnoreCase))
            {
                package.Warnings.Add($"根目录文件仅供展示，不部署：{kv.Key}");
                continue;
            }
            var rel = kv.Key["Contents/".Length..];
            try
            {
                rel = SafePath.ValidateRelative(rel);
                if (IsExecutable(rel))
                {
                    package.Blockers.Add(new PlanBlocker { Code = "DAZIP_EXECUTABLE",
                        Message = "DAZIP 含程序文件，已停止安装。请改用仅含游戏数据的版本。", RelativePath = rel });
                    continue;
                }
                if (!IsDazipContentPathAllowed(rel, uids, out var reason))
                {
                    package.Blockers.Add(new PlanBlocker
                    {
                        Code = "PATH_UNSAFE",
                        Message = reason,
                        RelativePath = rel
                    });
                    continue;
                }
                mappings.Add(new SourceFileMapping
                {
                    SourceMember = kv.Key,
                    Root = RootKind.User,
                    RelativeTarget = rel,
                    Length = kv.Value.Item1,
                    Sha256 = kv.Value.Item2,
                    IsExecutableLike = IsExecutable(rel)
                });
            }
            catch (PathSafetyException ex)
            {
                package.Blockers.Add(new PlanBlocker
                {
                    Code = ex.Code, Message = ex.Message, RelativePath = kv.Key
                });
            }
        }
        if (mappings.Count == 0)
            package.Blockers.Add(new PlanBlocker
            {
                Code = "PLAN_UNSUPPORTED_MANIFEST",
                Message = "DAZIP 没有可部署的 Contents/ 资源。"
            });
        var component = new ComponentDefinition
        {
            ComponentId = "dazip-" + SanitizeId(registrations[0].Key.Uid),
            DisplayName = registrations[0].Name.Length > 0
                ? registrations[0].Name
                : package.DisplayName,
            SourceId = package.SourceId,
            RecipeId = "dazip-addin",
            Scope = registrations.Any(r =>
                string.Equals(r.Key.ExtendedModuleUid, "DAO_PRC_EP_1", StringComparison.OrdinalIgnoreCase))
                ? ComponentScope.Awakening
                : ComponentScope.Core,
            DefaultSelected = true,
            Optional = false,
            Files = mappings,
            AddIns = registrations,
            Note = "按 AddInItem 的 UID 与 ExtendedModuleUID 复合键注册。"
        };
        package.Components.Add(component);
        package.DisplayName = component.DisplayName;
    }

    private static bool IsDazipContentPathAllowed(string rel, HashSet<string> uids, out string reason)
    {
        reason = "";
        var first = rel.Split('/')[0];
        if (string.Equals(first, "AddIns", StringComparison.OrdinalIgnoreCase))
        {
            var parts = rel.Split('/');
            if (parts.Length < 2)
            {
                reason = "AddIns 路径缺少 UID 目录。";
                return false;
            }
            if (!uids.Contains(parts[1]))
            {
                reason = $"资源 UID 目录“{parts[1]}”不在 Manifest 注册中。";
                return false;
            }
            return true;
        }
        if (string.Equals(first, "packages", StringComparison.OrdinalIgnoreCase))
            return true;
        reason = $"DAZIP 目标不在允许的 AddIns/ 或 packages/ 子树：{rel}";
        return false;
    }

    private static void AnalyzeLegacyOverride(SourcePackage package,
        Dictionary<string, (long, string)> files, XDocument manifest)
    {
        package.Format = SourceFormat.LegacyOverride;
        var item = manifest.Root!.Elements().FirstOrDefault(e => e.Name.LocalName == "OverrideItem");
        var title = ((string?)item?.Element(item.Name.Namespace + "Title")) ??
                    ((string?)item?.Element("Title")) ??
                    ((string?)item?.Attribute("Name")) ?? package.DisplayName;
        var version = (string?)item?.Element("Version") ?? "1.0";
        var component = new ComponentDefinition
        {
            ComponentId = "override-" + SanitizeId(Path.GetFileNameWithoutExtension(package.SourcePath)),
            DisplayName = title,
            SourceId = package.SourceId,
            RecipeId = "legacy-override",
            Scope = ComponentScope.Core,
            DefaultSelected = true,
            Optional = false,
            Note = $"旧式 OverrideList {version}；忽略其 FileList 命令，实际目标由管理器计算。"
        };
        const string prefix = "BioWare/Dragon Age/";
        foreach (var kv in files)
        {
            if (string.Equals(kv.Key, "Manifest.xml", StringComparison.OrdinalIgnoreCase)) continue;
            var rel = kv.Key.Replace('\\', '/');
            if (rel.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                rel = rel[prefix.Length..];
            rel = SafePath.ValidateRelative(rel);
            if (!UserTargetPolicy.IsAllowedOrdinary(rel, out var reason))
            {
                package.Blockers.Add(new PlanBlocker
                {
                    Code = "PATH_UNSAFE",
                    Message = reason,
                    RelativePath = rel
                });
                continue;
            }
            if (IsExecutable(rel))
            {
                package.Warnings.Add($"普通旧式包中的可执行文件不部署：{rel}");
                continue;
            }
            component.Files.Add(new SourceFileMapping
            {
                SourceMember = kv.Key,
                Root = RootKind.User,
                RelativeTarget = rel,
                Length = kv.Value.Item1,
                Sha256 = kv.Value.Item2
            });
        }
        if (component.Files.Count == 0)
        {
            package.Blockers.Add(new PlanBlocker
            {
                Code = "PLAN_EMPTY",
                Message = "旧式 .override 中没有可映射到 BioWare/Dragon Age/ 的普通资源。"
            });
        }
        package.DisplayName = title;
        package.Components.Add(component);
    }

    private static bool TryAnalyzeDafix(SourcePackage package, Dictionary<string, (long, string)> files)
    {
        // bin_ship 可能在压缩包根目录（官方 DAFix 发布包就是这样），也可能在子目录里。
        static bool IsBinShip(string p, string name) =>
            p.Equals("bin_ship/" + name, StringComparison.OrdinalIgnoreCase) ||
            p.EndsWith("/bin_ship/" + name, StringComparison.OrdinalIgnoreCase);
        var dafixFiles = files.Keys.Where(p =>
            IsBinShip(p, "DAFix.asi") || IsBinShip(p, "dinput8.dll") || IsBinShip(p, "DAFix.ini")).ToList();
        if (!dafixFiles.Any(p => p.EndsWith("DAFix.asi", StringComparison.OrdinalIgnoreCase)) ||
            !dafixFiles.Any(p => p.EndsWith("dinput8.dll", StringComparison.OrdinalIgnoreCase)))
            return false;
        var roots = dafixFiles.Select(p =>
        {
            var idx = p.IndexOf("bin_ship/", StringComparison.OrdinalIgnoreCase);
            return idx <= 0 ? "" : p[..idx].TrimEnd('/');
        }).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (roots.Count != 1)
        {
            package.Blockers.Add(new PlanBlocker
            {
                Code = "PLAN_UNSUPPORTED",
                Message = "DAFix 包内存在多个 bin_ship 根，需人工确认。"
            });
            return true;
        }
        var prefix = roots[0].Length == 0 ? "" : roots[0];
        var component = new ComponentDefinition
        {
            ComponentId = "dafix",
            DisplayName = "DAFix（专用配方）",
            SourceId = package.SourceId,
            RecipeId = "dafix-v1",
            Scope = ComponentScope.Dafix,
            DefaultSelected = true,
            Optional = true,
            RequiresExplicitConsent = true,
            Note = "会写入 GAME/bin_ship；默认阻止替换来源不同的 dinput8.dll，需单独确认。"
        };
        foreach (var name in new[] { "DAFix.asi", "dinput8.dll", "DAFix.ini" })
        {
            var expected = (prefix.Length == 0 ? "" : prefix + "/") + "bin_ship/" + name;
            var key = files.Keys.FirstOrDefault(p =>
                string.Equals(NormalizeSlashes(p), expected, StringComparison.OrdinalIgnoreCase));
            if (key is null) continue;
            component.Files.Add(new SourceFileMapping
            {
                SourceMember = key,
                Root = RootKind.Game,
                RelativeTarget = "bin_ship/" + name,
                Length = files[key].Item1,
                Sha256 = files[key].Item2,
                IsExecutableLike = true
            });
        }
        foreach (var extra in files.Keys.Where(p =>
                     !component.Files.Any(f => string.Equals(f.SourceMember, p, StringComparison.OrdinalIgnoreCase))))
            package.Warnings.Add($"DAFix 专用配方未部署额外文件：{extra}");
        package.IsDafix = true;
        package.DisplayName = "DAFix 合成样本";
        package.Components.Add(component);
        return true;
    }

    private static bool TryAnalyzeTactics(SourcePackage package, Dictionary<string, (long, string)> files)
    {
        var sp = files.Keys.Where(p =>
            p.StartsWith("modules/Single Player/override/", StringComparison.OrdinalIgnoreCase) &&
            p.EndsWith("/exptable.gda", StringComparison.OrdinalIgnoreCase)).ToList();
        var ep = files.Keys.Where(p =>
            p.StartsWith("packages/core_ep1/override/", StringComparison.OrdinalIgnoreCase) &&
            p.EndsWith("/exptable_gxa.gda", StringComparison.OrdinalIgnoreCase)).ToList();
        if (sp.Count == 0 && ep.Count == 0) return false;
        package.IsTacticsPackage = true;
        package.DisplayName = "20 个基础战术槽";
        if (sp.Count > 0)
        {
            package.Components.Add(new ComponentDefinition
            {
                ComponentId = "tactics-sp",
                DisplayName = "20 个基础战术槽（本篇）",
                SourceId = package.SourceId,
                RecipeId = "tactics-base",
                Scope = ComponentScope.SinglePlayer,
                DefaultSelected = true,
                Optional = true,
                Files = sp.Select(p => Mapping(p, files[p], RootKind.User, p)).ToList(),
                Note = "只写入 modules/Single Player/override，不进入通用 override。"
            });
        }
        if (ep.Count > 0)
        {
            package.Components.Add(new ComponentDefinition
            {
                ComponentId = "tactics-ep1",
                DisplayName = "20 个基础战术槽（《觉醒》）",
                SourceId = package.SourceId,
                RecipeId = "tactics-awakening",
                Scope = ComponentScope.Awakening,
                DefaultSelected = true,
                Optional = true,
                Files = ep.Select(p => Mapping(p, files[p], RootKind.User, p)).ToList(),
                Note = "只写入 packages/core_ep1/override；其他 DLC 的实机读取状态待验。"
            });
        }
        foreach (var extra in files.Keys.Where(p =>
                     !sp.Contains(p, StringComparer.OrdinalIgnoreCase) &&
                     !ep.Contains(p, StringComparer.OrdinalIgnoreCase)))
            package.Warnings.Add($"战术槽配方未纳入额外文件：{extra}");
        return true;
    }

    /// <summary>
    /// 天邈1.05 精修（作者整理的 ZIP）：override/Tianmiao105_*/ 下是完整一套英文语言槽资源
    /// （TLK、fonts_en-us.gfx、地图 DDS、片头 BIK）。整个文件夹原样放进 packages/core/override，
    /// 说明与字体许可证不部署。与 3DM 互斥，由语言模式统一切换。
    /// </summary>
    private static bool TryAnalyzeTianmiao(SourcePackage package, Dictionary<string, (long, string)> files)
    {
        var relevant = new List<(string Key, string Folder, string Inner)>();
        foreach (var key in files.Keys)
        {
            var n = NormalizeSlashes(key);
            var idx = n.StartsWith("override/", StringComparison.OrdinalIgnoreCase) ? 0 :
                n.IndexOf("/override/", StringComparison.OrdinalIgnoreCase) is var at && at >= 0 ? at + 1 : -1;
            if (idx < 0) continue;
            var rel = n[(idx + "override/".Length)..];
            var slash = rel.IndexOf('/');
            if (slash <= 0) continue;
            var folder = rel[..slash];
            if (!folder.StartsWith("Tianmiao", StringComparison.OrdinalIgnoreCase)) continue;
            var rest = rel[(slash + 1)..];
            if (rest.Length == 0 || IsExecutable(rest)) continue;
            relevant.Add((key, folder, rest));
        }
        if (relevant.Count == 0) return false;
        var folders = relevant.Select(r => r.Folder).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (folders.Count != 1)
        {
            package.Blockers.Add(new PlanBlocker
            {
                Code = "ARCHIVE_UNSUPPORTED",
                Message = "这个天邈压缩包里同时有多个版本的文件夹（" + string.Join("、", folders) +
                          "）。两个版本只能装一个，请分别打包后再导入。"
            });
            return true;
        }
        var folderName = folders[0];
        if (!relevant.Any(r => r.Inner.EndsWith(".tlk", StringComparison.OrdinalIgnoreCase)))
            return false;
        var bilingual = folderName.Contains("Bilingual", StringComparison.OrdinalIgnoreCase);
        var component = new ComponentDefinition
        {
            ComponentId = bilingual ? "tianmiao-bilingual" : "tianmiao-font",
            DisplayName = bilingual ? "天邈1.05 中英对照（霞鹜文楷）" : "天邈1.05 精修中文（霞鹜文楷）",
            SourceId = package.SourceId,
            RecipeId = "tianmiao-1.05",
            Scope = ComponentScope.Language,
            IsLanguage = true,
            DefaultSelected = false,
            Optional = true,
            Note = "整个 " + folderName + " 文件夹放入 packages/core/override；游戏语言保持 English，并开启字幕。" +
                   "与 3DM 汉化互斥，切换时由管理器在同一事务里停用另一套。"
        };
        foreach (var (key, _, rest) in relevant)
            component.Files.Add(Mapping(key, files[key], RootKind.User,
                "packages/core/override/" + folderName + "/" + rest));
        package.IsLanguagePackage = true;
        package.DisplayName = component.DisplayName;
        package.Components.Add(component);
        return true;
    }

    private static bool TryAnalyzeThreeDm(SourcePackage package, Dictionary<string, (long, string)> files)
    {
        // Real 3DMv3_ChineseSimplified_English_1.2 structure has 4 Language TLKs, one
        // fonts_en-us.gfx and 22 DLC TLKs. Keep both Language/ and DLC/ trees; never flatten
        // or silently drop DLC text.
        var relevant = new List<(string Key, string Rel3)>();
        foreach (var key in files.Keys)
        {
            var n = NormalizeSlashes(key);
            var idx = n.StartsWith("3DM/", StringComparison.OrdinalIgnoreCase) ? 0 :
                n.IndexOf("/3DM/", StringComparison.OrdinalIgnoreCase) is var slash && slash >= 0
                    ? slash + 1 : -1;
            if (idx < 0) continue;
            var rel3 = n[(idx + 4)..];
            var ext = Path.GetExtension(rel3);
            var isLanguage = rel3.StartsWith("Language/", StringComparison.OrdinalIgnoreCase) &&
                             (ext.Equals(".tlk", StringComparison.OrdinalIgnoreCase) ||
                              ext.Equals(".gfx", StringComparison.OrdinalIgnoreCase));
            var isDlc = rel3.StartsWith("DLC/", StringComparison.OrdinalIgnoreCase) &&
                        ext.Equals(".tlk", StringComparison.OrdinalIgnoreCase);
            if (isLanguage || isDlc) relevant.Add((key, rel3));
        }
        if (relevant.Count == 0) return false;
        var component = new ComponentDefinition
        {
            ComponentId = "3dm-bilingual",
            DisplayName = "3DM 中英双语",
            SourceId = package.SourceId,
            RecipeId = "3dm-v1.2",
            Scope = ComponentScope.Language,
            IsLanguage = true,
            DefaultSelected = false,
            Optional = true,
            Note = "部署 3DM/Language 的 4 个 TLK 与字体，以及 3DM/DLC 的 22 个 TLK；" +
                   "混合字体方案只替换 fonts_en-us.gfx，普通 TLK 字节保持不变。DLL/EXE 在流程外。"
        };
        foreach (var (key, rel3) in relevant)
        {
            var rel = "packages/core/override/3DM/" + rel3;
            component.Files.Add(Mapping(key, files[key], RootKind.User, rel));
        }
        if (!component.Files.Any(f => f.RelativeTarget.EndsWith("fonts_en-us.gfx",
                StringComparison.OrdinalIgnoreCase)))
            package.Warnings.Add("3DM 结构中未找到 fonts_en-us.gfx；双语文本仍可单独部署。");
        var relevantKeys = relevant.Select(x => x.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var extra in files.Keys.Where(p => !relevantKeys.Contains(p)))
        {
            if (IsExecutable(extra))
                package.Warnings.Add($"3DM 包中的可执行文件不部署：{extra}");
            else
                package.Warnings.Add($"3DM 语言配方未纳入额外文件：{extra}");
        }
        package.IsLanguagePackage = true;
        package.DisplayName = "3DM 中英双语";
        package.Components.Add(component);
        return true;
    }

    private static void AnalyzeGeneric(SourcePackage package, Dictionary<string, (long, string)> files)
    {
        var normalized = files.ToDictionary(kv => NormalizeSlashes(kv.Key), kv => kv.Value,
            StringComparer.OrdinalIgnoreCase);
        var all = normalized.Keys.Where(k => !k.Equals("Manifest.xml", StringComparison.OrdinalIgnoreCase)).ToList();
        if (all.Count == 0)
        {
            package.Blockers.Add(new PlanBlocker { Code = "PLAN_EMPTY", Message = "归档中没有文件。" });
            return;
        }
        // Keep original member spelling so staging can always find the entry.
        var mapped = all.Select(original => (Original: original,
            Rel: NormalizeSlashes(StripLegacyPrefix(original)))).ToList();
        // A single wrapper directory such as "MyMod/" is removed only when the rest is an
        // unambiguous DAO tree. A normal resource tree keeps its top-level directory.
        var common = CommonFirstSegment(mapped.Select(m => m.Rel));
        if (!string.IsNullOrEmpty(common) &&
            mapped.All(m => m.Rel.StartsWith(common + "/", StringComparison.OrdinalIgnoreCase)))
        {
            var remainder = mapped.Select(m => m.Rel[(common.Length + 1)..]).ToList();
            if (remainder.Count > 0 &&
                remainder.All(p => UserTargetPolicy.IsAllowedOrdinary(p, out _)))
            {
                mapped = mapped.Select(m => (m.Original, m.Rel[(common.Length + 1)..])).ToList();
            }
        }
        var component = new ComponentDefinition
        {
            ComponentId = "generic-" + SanitizeId(package.DisplayName),
            DisplayName = package.DisplayName,
            SourceId = package.SourceId,
            RecipeId = package.IsFolder ? "folder-tree" : "generic-tree",
            Scope = ComponentScope.Core,
            DefaultSelected = true,
            Optional = false
        };
        var languageLike = mapped.Count(m =>
            Path.GetExtension(m.Rel).Equals(".tlk", StringComparison.OrdinalIgnoreCase) ||
            Path.GetExtension(m.Rel).Equals(".gfx", StringComparison.OrdinalIgnoreCase)) >= 2;
        if (languageLike)
        {
            component.IsLanguage = true;
            component.DefaultSelected = false;
            component.Optional = true;
            component.Scope = ComponentScope.Language;
            component.ComponentId = "language-" + SanitizeId(package.DisplayName);
            component.DisplayName = package.DisplayName + "（语言资源）";
        }
        foreach (var item in mapped)
        {
            var original = item.Original;
            var rel = item.Rel;
            if (IsExecutable(rel) || ExecutableExtensions.Contains(Path.GetExtension(rel)))
            {
                package.Warnings.Add($"普通路径不部署可执行文件：{original}");
                continue;
            }
            string target;
            if (rel.StartsWith("override/", StringComparison.OrdinalIgnoreCase))
                target = "packages/core/" + rel;
            else if (UserTargetPolicy.IsAllowedOrdinary(rel, out _))
                target = rel;
            else
                target = "packages/core/override/" + package.DisplayName + "/" + rel;
            target = NormalizeSlashes(target);
            try
            {
                target = SafePath.ValidateRelative(target);
            }
            catch (PathSafetyException ex)
            {
                package.Blockers.Add(new PlanBlocker
                {
                    Code = ex.Code, Message = ex.Message, RelativePath = rel
                });
                continue;
            }
            if (!UserTargetPolicy.IsAllowedOrdinary(target, out var reason))
            {
                package.Blockers.Add(new PlanBlocker
                {
                    Code = "PATH_UNSAFE", Message = reason, RelativePath = target
                });
                continue;
            }
            component.Files.Add(new SourceFileMapping
            {
                SourceMember = original,
                Root = RootKind.User,
                RelativeTarget = target,
                Length = normalized[original].Item1,
                Sha256 = normalized[original].Item2
            });
        }
        if (component.Files.Count == 0)
        {
            package.Blockers.Add(new PlanBlocker
            {
                Code = "PLAN_UNSUPPORTED",
                Message = "源中没有可安全部署的普通资源；不执行 EXE/DLL/脚本。"
            });
            return;
        }
        if (languageLike)
        {
            package.IsLanguagePackage = true;
            component.Note = "识别到语言文本与字体，必须由语言选择显式启用，默认保留现有。";
        }
        var dainLike = package.DisplayName.Contains("Dain", StringComparison.OrdinalIgnoreCase) ||
                       mapped.Any(m => m.Rel.Contains("Dain's Fixes", StringComparison.OrdinalIgnoreCase));
        if (dainLike)
        {
            package.Warnings.Add("未匹配已验证的 Dain’s Fixes 版本/来源指纹；保留通用组件，" +
                                 "安装前必须人工核对核心、Bug Fixes、体验、可选组和战术槽路由。");
            component.Note = "Dain 结构未绑定已验证来源指纹；需要人工确认，不能仅凭目录名自动拆组。";
        }
        package.Components.Add(component);
    }

    private static SourceFileMapping Mapping(string source, (long Length, string Sha) info,
        RootKind root, string relative) => new()
    {
        SourceMember = source,
        Root = root,
        RelativeTarget = SafePath.ValidateRelative(relative),
        Length = info.Length,
        Sha256 = info.Sha,
        IsExecutableLike = IsExecutable(relative)
    };

    private static string StripLegacyPrefix(string path)
    {
        const string prefix = "BioWare/Dragon Age/";
        return path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? path[prefix.Length..] : path;
    }

    private static string? CommonFirstSegment(IEnumerable<string> paths)
    {
        string? common = null;
        foreach (var p in paths)
        {
            var idx = p.IndexOf('/');
            if (idx <= 0) return null;
            var first = p[..idx];
            if (common is null) common = first;
            else if (!string.Equals(common, first, StringComparison.OrdinalIgnoreCase)) return null;
        }
        return common;
    }

    private static bool IsExecutable(string path) =>
        ExecutableExtensions.Contains(Path.GetExtension(path));

    private static string NormalizeSlashes(string path) => path.Replace('\\', '/');

    public static string SanitizeId(string value)
    {
        var chars = value.Select(c => char.IsLetterOrDigit(c) || c is '-' or '_' ? c : '-').ToArray();
        var s = new string(chars).Trim('-');
        return s.Length == 0 ? "item" : s[..Math.Min(s.Length, 64)].ToLowerInvariant();
    }

    private static void AddIntraPackageConflicts(SourcePackage package)
    {
        var files = package.Components.SelectMany(c => c.Files.Select(f => (Component: c, File: f)))
            .GroupBy(x => (x.File.Root, Name: Path.GetFileName(x.File.RelativeTarget)),
                new RootNameComparer())
            .Where(g => g.Select(x => x.File.Sha256).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1);
        foreach (var group in files)
        {
            var candidates = group.Select(x => new ConflictCandidate
            {
                Path = x.File.RelativeTarget,
                Sha256 = x.File.Sha256 ?? "",
                SourceId = x.Component.SourceId,
                ComponentId = x.Component.ComponentId,
                Length = x.File.Length
            }).ToList();
            var name = Path.GetFileName(group.Key.Name);
            package.DiscoveryConflicts.Add(new PlanConflict
            {
                ConflictId = "intra-" + Hashing.Sha256Text(name)[..10],
                Kind = "intra_package_same_name",
                Scope = group.Key.Root.ToString(),
                ResourceKey = name,
                PriorityKnown = false,
                PriorityEvidence = "同一压缩包内同名资源位于不同子目录；附件未提供 Steam 终极版实际读取顺序。",
                Candidates = candidates,
                Blocking = true,
                Message = $"包内同名异内容资源：{name}。需要明确选择版本，不能按压缩包顺序取最后一个。"
            });
        }
    }

    private sealed class RootNameComparer : IEqualityComparer<(RootKind Root, string Name)>
    {
        public bool Equals((RootKind Root, string Name) x, (RootKind Root, string Name) y) =>
            x.Root == y.Root && string.Equals(x.Name, y.Name, StringComparison.OrdinalIgnoreCase);
        public int GetHashCode((RootKind Root, string Name) obj) =>
            HashCode.Combine(obj.Root, obj.Name.ToUpperInvariant());
    }
}

public static class UserTargetPolicy
{
    private static readonly string[] AllowedRoots = ["AddIns", "packages", "modules"];

    public static bool IsAllowedOrdinary(string relative, out string reason)
    {
        reason = "";
        var clean = relative.Replace('\\', '/');
        var first = clean.Split('/')[0];
        if (!AllowedRoots.Contains(first, StringComparer.OrdinalIgnoreCase))
        {
            reason = $"普通安装只允许 USER 下的 AddIns/packages/modules 资源子树：{relative}";
            return false;
        }
        if (clean.StartsWith("Settings/", StringComparison.OrdinalIgnoreCase) ||
            clean.StartsWith("Characters/", StringComparison.OrdinalIgnoreCase) ||
            clean.StartsWith("Logs/", StringComparison.OrdinalIgnoreCase))
        {
            reason = $"保护目录不可由普通资源写入：{relative}";
            return false;
        }
        return true;
    }

    public static bool IsAllowedXml(string relative) =>
        string.Equals(relative.Replace('\\', '/'), "Settings/AddIns.xml", StringComparison.OrdinalIgnoreCase);
}
