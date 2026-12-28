using System.Text;
using DaoModManager.Core.AddIns;
using DaoModManager.Core.Models;
using DaoModManager.Core.Security;
using DaoModManager.Core.Sources;
using DaoModManager.Core.Util;

namespace DaoModManager.Core.Planning;

public sealed class PlanBuilder
{
    public DeploymentPlan Build(AppProfile profile, InventorySnapshot inventory,
        IReadOnlyList<SourcePackage> packages, SelectionRequest selection)
    {
        var plan = new DeploymentPlan
        {
            ProfileId = profile.ProfileId,
            Kind = "install",
            Title = packages.Count == 1 ? packages[0].DisplayName : $"合并安装（{packages.Count} 个源）",
            LanguageMode = LanguageModeIds.ToId(selection.LanguageMode),
            SourceHashes = packages.Select(p => p.SourceSha256)
                .Where(s => !string.IsNullOrEmpty(s)).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
        };

        foreach (var package in packages)
        {
            foreach (var blocker in package.Blockers)
            {
                blocker.Details ??= $"来源：{package.DisplayName}";
                plan.Blockers.Add(blocker);
            }
            foreach (var warning in package.Warnings)
                plan.Notes.Add($"{package.DisplayName}：{warning}");
        }
        if (selection.LanguageMode == LanguageMode.Tianmiao)
        {
            plan.Blockers.Add(new PlanBlocker
            {
                Code = "TIANMIAO_MANUAL",
                Message = "天邈旧安装器没有经过验证的版本与完整写入清单，首版只做检测与手动指引，不执行旧 EXE。",
                CanOverride = false,
                Details = "请按原发布说明手动卸载/安装，并保留现有汉化文件；完成后重新扫描。"
            });
        }

        var selected = ResolveSelectedComponents(packages, selection, plan);
        plan.SelectedComponents = selected.Select(c => c.Component.ComponentId).Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();

        if (LanguageModeIds.IsTianmiaoPackage(selection.LanguageMode))
        {
            var want = LanguageModeIds.TianmiaoComponentId(selection.LanguageMode);
            if (!selected.Any(c => string.Equals(c.Component.ComponentId, want, StringComparison.OrdinalIgnoreCase)))
            {
                plan.Blockers.Add(new PlanBlocker
                {
                    Code = "LANGUAGE_SOURCE_REQUIRED",
                    Message = "选择了" + LanguageModeIds.DisplayName(selection.LanguageMode) + "，但没有找到对应的天邈压缩包。",
                    Details = "整合包的 payload 里应有对应的 天邈1.05精修_*.zip；也可以把它拖进管理器。"
                });
            }
        }

        if (selection.LanguageMode == LanguageMode.ThreeDmBilingual ||
            selection.LanguageMode == LanguageMode.ThreeDmHybrid)
        {
            if (!selected.Any(c => c.Component.IsLanguage &&
                                   c.Component.RecipeId.StartsWith("3dm", StringComparison.OrdinalIgnoreCase)))
            {
                plan.Blockers.Add(new PlanBlocker
                {
                    Code = "LANGUAGE_SOURCE_REQUIRED",
                    Message = "选择了 3DM 双语，但没有提供可校验的 3DM 语言源包。",
                    Details = "请从明确来源取得 3DMv3_ChineseSimplified_English_1.2，再拖入管理器。"
                });
            }
        }

        var candidates = BuildCandidateFiles(selected, selection, plan);
        // Expand only the verified add-on, before normal collision checks.
        var friendly = selected.FirstOrDefault(sc =>
            string.Equals(sc.Package.SourceSha256, AwakeningSupport.PackHash, StringComparison.OrdinalIgnoreCase));
        if (friendly is not null)
        {
            foreach (var local in AwakeningSupport.Prepare(profile,plan))
                candidates.Add(new CandidateFile(new SourcePackage {
                    SourceId=friendly.Package.SourceId, SourcePath=local.Path,
                    SourceSha256=friendly.Package.SourceSha256
                },friendly.Component,local.Mapping));
        }
        else if (inventory.Files.Any(f=>f.Root==RootKind.User &&
            (f.RelativePath.StartsWith(AwakeningSupport.Prefix,StringComparison.OrdinalIgnoreCase) ||
             f.RelativePath.StartsWith("packages/core/override/z-no-friendly-fire/",StringComparison.OrdinalIgnoreCase))))
            plan.Notes.Add("检测到已有无友伤文件。取消勾选不会卸载，请在历史中核对原事务及同批组件。");
        var fileOps = BuildFileOperations(profile, inventory, candidates, selection, plan);
        plan.FileOps = fileOps;
        DetectDafixConflicts(profile, inventory, plan, selection);
        DetectTargetConflicts(profile, inventory, plan, selection);
        ApplyTargetConflictDecisions(profile, inventory, plan, selection);
        DetectProtectedResourceConflicts(inventory, plan, selection);
        DetectResourceConflicts(inventory, plan, selection);
        ApplyResourceConflictDecisions(inventory, plan, selection);
        AddDiscoveryConflicts(packages, plan, selection);
        BuildXmlPlan(profile, inventory, selected, plan);
        CheckCampaignDependencies(profile, inventory, selected, plan);

        if (plan.RequiresDafixConsent && !selection.DafixConsent)
        {
            plan.Blockers.Add(new PlanBlocker
            {
                Code = "DAFIX_CONFIRM_REQUIRED",
                Message = "DAFix 专用配方需要单独确认；未确认前不写入游戏目录。",
                CanOverride = true,
                Details = "确认来源、版本与 bin_ship 目标后才可进入同一事务。"
            });
        }
        ComputeDiskRequirement(profile, inventory, plan);
        plan.Blockers = plan.Blockers
            .GroupBy(b => b.Code + "|" + (b.RelativePath ?? "") + "|" + (b.ConflictId ?? ""))
            .Select(g => g.First()).ToList();
        PlanFingerprint.Apply(plan, profile);
        return plan;
    }

    private sealed record SelectedComponent(SourcePackage Package, ComponentDefinition Component);

    private static List<SelectedComponent> ResolveSelectedComponents(IReadOnlyList<SourcePackage> packages,
        SelectionRequest selection, DeploymentPlan plan)
    {
        var all = packages.SelectMany(p => p.Components.Select(c => new SelectedComponent(p, c))).ToList();
        var lookup = all.GroupBy(x => x.Component.ComponentId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);
        var ids = new HashSet<string>(selection.SelectedComponents, StringComparer.OrdinalIgnoreCase);
        if (ids.Count == 0 && selection.UseDefaultComponentsWhenEmpty)
        {
            foreach (var c in all.Where(c => c.Component.DefaultSelected && !c.Component.IsLanguage))
                ids.Add(c.Component.ComponentId);
        }
        // Language modes are authoritative for language components.
        if (selection.LanguageMode is LanguageMode.ThreeDmBilingual or LanguageMode.ThreeDmHybrid)
        {
            // Only one complete translation can be active: drop Tianmiao components.
            ids.RemoveWhere(id => lookup.TryGetValue(id, out var list) && list.Any(x => x.Component.IsLanguage &&
                x.Component.RecipeId.StartsWith("tianmiao", StringComparison.OrdinalIgnoreCase)));
            foreach (var c in all.Where(c => c.Component.IsLanguage &&
                                              c.Component.RecipeId.StartsWith("3dm", StringComparison.OrdinalIgnoreCase)))
                ids.Add(c.Component.ComponentId);
        }
        if (LanguageModeIds.IsTianmiaoPackage(selection.LanguageMode))
        {
            var want = LanguageModeIds.TianmiaoComponentId(selection.LanguageMode)!;
            ids.RemoveWhere(id => !string.Equals(id, want, StringComparison.OrdinalIgnoreCase) &&
                                  lookup.TryGetValue(id, out var list) && list.Any(x => x.Component.IsLanguage));
            if (lookup.ContainsKey(want)) ids.Add(want);
        }
        // Default selection never includes language resources. If the player explicitly
        // selects a language-like component while mode is keep-existing, the plan still shows
        // it and the protected-resource checks block any accidental overwrite.

        var expanded = new HashSet<string>(ids, StringComparer.OrdinalIgnoreCase);
        var queue = new Queue<string>(ids);
        while (queue.Count > 0)
        {
            var id = queue.Dequeue();
            if (!lookup.TryGetValue(id, out var comps)) continue;
            foreach (var c in comps)
            {
                foreach (var req in c.Component.Requires)
                {
                    if (!lookup.ContainsKey(req))
                    {
                        plan.Blockers.Add(new PlanBlocker
                        {
                            Code = "DEPENDENCY_MISSING",
                            Message = $"组件“{c.Component.DisplayName}”依赖缺失：{req}",
                            Details = "缺少依赖或依赖形成环时不会部分部署。"
                        });
                        continue;
                    }
                    if (expanded.Add(req)) queue.Enqueue(req);
                }
            }
        }
        var selected = new List<SelectedComponent>();
        foreach (var id in expanded)
        {
            if (!lookup.TryGetValue(id, out var comps))
            {
                plan.Notes.Add($"已选择但未找到组件：{id}");
                continue;
            }
            foreach (var c in comps)
            {
                if (!c.Component.AutomaticDeployment)
                {
                    plan.Blockers.Add(new PlanBlocker
                    {
                        Code = "MANUAL_COMPONENT",
                        Message = $"组件“{c.Component.DisplayName}”只能手动处理。",
                        Details = c.Component.Note
                    });
                    continue;
                }
                selected.Add(c);
            }
        }
        return selected;
    }

    private sealed record CandidateFile(SourcePackage Package, ComponentDefinition Component,
        SourceFileMapping Mapping);

    private static List<CandidateFile> BuildCandidateFiles(List<SelectedComponent> selected,
        SelectionRequest selection, DeploymentPlan plan)
    {
        var result = new List<CandidateFile>();
        foreach (var sc in selected)
        {
            foreach (var mapping in sc.Component.Files)
            {
                if (selection.LanguageMode == LanguageMode.ThreeDmHybrid &&
                    sc.Component.IsLanguage && mapping.Root == RootKind.User &&
                    mapping.RelativeTarget.EndsWith("/fonts_en-us.gfx", StringComparison.OrdinalIgnoreCase) &&
                    !string.IsNullOrWhiteSpace(selection.HybridFontOutputPath))
                    continue;
                result.Add(new CandidateFile(sc.Package, sc.Component, mapping));
            }
        }
        if (selection.LanguageMode == LanguageMode.ThreeDmHybrid)
        {
            if (string.IsNullOrWhiteSpace(selection.HybridFontOutputPath) ||
                !File.Exists(selection.HybridFontOutputPath))
            {
                plan.Blockers.Add(new PlanBlocker
                {
                    Code = "HYBRID_FONT_REQUIRED",
                    Message = "混合字体尚未生成；当前只能保留标准 3DM 双语或先完成本机构建。",
                    Details = "生成失败不会触碰语言目录，可退回标准双语方案。"
                });
            }
            else
            {
                var output = Path.GetFullPath(selection.HybridFontOutputPath);
                var sha = Hashing.Sha256File(output);
                if (!string.IsNullOrEmpty(selection.HybridFontOutputSha256) &&
                    !string.Equals(sha, selection.HybridFontOutputSha256, StringComparison.OrdinalIgnoreCase))
                {
                    plan.Blockers.Add(new PlanBlocker
                    {
                        Code = "HYBRID_FONT_HASH_MISMATCH",
                        Message = "混合字体成品哈希与已确认记录不一致，拒绝部署。"
                    });
                }
                else
                {
                    var lang = selected.FirstOrDefault(c => c.Component.IsLanguage &&
                        c.Component.RecipeId.StartsWith("3dm", StringComparison.OrdinalIgnoreCase));
                    if (lang is not null)
                    {
                        var length = new FileInfo(output).Length;
                        var mapping = new SourceFileMapping
                        {
                            SourceMember = "",
                            Root = RootKind.User,
                            RelativeTarget = "packages/core/override/3DM/Language/fonts_en-us.gfx",
                            Length = length,
                            Sha256 = sha,
                            IsExecutableLike = false
                        };
                        var comp = new ComponentDefinition
                        {
                            ComponentId = "3dm-hybrid-font",
                            DisplayName = "3DM 双语＋混合字体（本地生成）",
                            SourceId = lang.Component.SourceId,
                            RecipeId = "dao-hybrid-font",
                            Scope = ComponentScope.Language,
                            IsLanguage = true,
                            Files = [mapping]
                        };
                        result.Add(new CandidateFile(lang.Package, comp, mapping));
                        plan.LanguageBuildOutputSource = output;
                        plan.SelectedComponents.Add(comp.ComponentId);
                        plan.Notes.Add("混合字体仅部署生成的 fonts_en-us.gfx；3DM TLK 与其他资源哈希不变。");
                    }
                    else
                    {
                        plan.Blockers.Add(new PlanBlocker
                        {
                            Code = "HYBRID_FONT_REQUIRES_BILINGUAL",
                            Message = "混合字体必须与 3DM 双语组件一起使用。"
                        });
                    }
                }
            }
        }
        return result;
    }

    private static List<FileOperation> BuildFileOperations(AppProfile profile, InventorySnapshot inventory,
        List<CandidateFile> candidates, SelectionRequest selection, DeploymentPlan plan)
    {
        var list = new List<FileOperation>();
        foreach (var c in candidates)
        {
            var m = c.Mapping;
            try
            {
                var target = SafePath.ValidateRelative(m.RelativeTarget);
                if (m.Root == RootKind.User && !UserTargetPolicy.IsAllowedOrdinary(target, out var reason))
                {
                    plan.Blockers.Add(new PlanBlocker
                    {
                        Code = "PATH_UNSAFE", Message = reason, RelativePath = target
                    });
                    continue;
                }
                if (m.Root == RootKind.Game)
                {
                    var gameAllowed = c.Component.Scope == ComponentScope.Dafix &&
                                      target.StartsWith("bin_ship/", StringComparison.OrdinalIgnoreCase) &&
                                      new[] { "DAFix.asi", "DAFix.ini", "dinput8.dll" }
                                          .Contains(Path.GetFileName(target), StringComparer.OrdinalIgnoreCase);
                    if (!gameAllowed)
                    {
                        plan.Blockers.Add(new PlanBlocker
                        {
                            Code = "PATH_UNSAFE",
                            Message = "普通包不得写入 GAME；只有 DAFix 专用配方可写 bin_ship 指定文件。",
                            RelativePath = target
                        });
                        continue;
                    }
                }
                var rootPath = m.Root == RootKind.User ? profile.UserRoot : profile.GameRoot;
                var targetPath = SafePath.CombineUnderRoot(rootPath, target);
                SafePath.EnsureNoEscapingReparsePoint(rootPath, targetPath);
                var existing = inventory.Files.FirstOrDefault(f =>
                    f.Root == m.Root && string.Equals(f.RelativePath, target, StringComparison.OrdinalIgnoreCase));
                var exists = File.Exists(targetPath);
                var before = exists ? Hashing.Sha256File(targetPath) : null;
                var action = !exists ? FileAction.Add :
                    string.Equals(before, m.Sha256, StringComparison.OrdinalIgnoreCase)
                        ? FileAction.NoOp : FileAction.Replace;
                if (action==FileAction.Replace && AwakeningSupport.Recognized(target,m.Sha256))
                {
                    plan.Notes.Add("无友伤的《觉醒》脚本被改过，已保留你的版本，其余照常安装："+target);
                    continue;
                }
                var protectedTarget = existing?.IsProtected == true ||
                                      inventory.ProtectedResourceNames.Contains(
                                          Path.GetFileName(target), StringComparer.OrdinalIgnoreCase) &&
                                      (Path.GetExtension(target).Equals(".tlk", StringComparison.OrdinalIgnoreCase) ||
                                       Path.GetExtension(target).Equals(".gfx", StringComparison.OrdinalIgnoreCase));
                var sourcePath = string.IsNullOrWhiteSpace(m.SourceMember) ? profile.DataRoot : c.Package.SourcePath;
                list.Add(new FileOperation
                {
                    OperationId = "file-" + Hashing.Sha256Text(m.Root + "|" + target + "|" + m.Sha256)[..12],
                    Root = m.Root,
                    RelativePath = target,
                    Action = action,
                    BeforeSha256 = before,
                    AfterSha256 = m.Sha256,
                    SourceId = c.Component.ComponentId == "3dm-hybrid-font"
                        ? "hybrid-font"
                        : c.Package.SourceId,
                    SourcePath = c.Component.ComponentId == "3dm-hybrid-font"
                        ? selection.HybridFontOutputPath
                        : c.Package.SourcePath,
                    SourceMember = c.Component.ComponentId == "3dm-hybrid-font"
                        ? null : m.SourceMember,
                    ComponentId = c.Component.ComponentId,
                    Length = m.Length,
                    PreexistingIdentical = action == FileAction.NoOp,
                    Protected = protectedTarget,
                    Note = action == FileAction.NoOp
                        ? protectedTarget ? "已存在且内容相同；保留受保护文件。" : "已存在且哈希一致；保留原文件。"
                        : null
                });
                // 已经装好且内容一致（NoOp）时不需要再确认。
                if (c.Component.Scope == ComponentScope.Dafix && action != FileAction.NoOp)
                    plan.RequiresDafixConsent = true;
            }
            catch (PathSafetyException ex)
            {
                plan.Blockers.Add(new PlanBlocker
                {
                    Code = ex.Code, Message = ex.Message, RelativePath = m.RelativeTarget
                });
            }
        }
        return list.OrderBy(o => o.Root).ThenBy(o => o.RelativePath, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static void DetectDafixConflicts(AppProfile profile, InventorySnapshot inventory,
        DeploymentPlan plan, SelectionRequest selection)
    {
        foreach (var op in plan.FileOps.Where(o => o.Root == RootKind.Game &&
                                                   o.ComponentId is not null &&
                                                   o.Action is FileAction.Replace or FileAction.Add).ToList())
        {
            // 配置文件（DAFix.ini 等）已经存在且内容不同：多半是玩家自己调过（比如阴影分辨率），
            // 保留玩家的版本，不覆盖、也不拦住安装。
            if (op.Action == FileAction.Replace &&
                Path.GetExtension(op.RelativePath).Equals(".ini", StringComparison.OrdinalIgnoreCase))
            {
                plan.FileOps.Remove(op);
                plan.Notes.Add($"保留你自己的 {Path.GetFileName(op.RelativePath)}（配置文件不覆盖）。");
                continue;
            }
            plan.RequiresDafixConsent = true;
            if (op.Action != FileAction.Replace) continue;
            if (string.Equals(op.BeforeSha256, op.AfterSha256, StringComparison.OrdinalIgnoreCase)) continue;
            var isLoader = string.Equals(Path.GetFileName(op.RelativePath), "dinput8.dll",
                StringComparison.OrdinalIgnoreCase);
            var id = "dafix-" + (isLoader ? "loader" : "file") + "-" +
                     Hashing.Sha256Text(op.RelativePath)[..8];
            var conflict = new PlanConflict
            {
                ConflictId = id,
                Kind = isLoader ? "dafix_loader_conflict" : "dafix_existing_file",
                Scope = "GAME/bin_ship",
                ResourceKey = Path.GetFileName(op.RelativePath),
                RelativePath = op.RelativePath,
                PriorityKnown = true,
                PriorityEvidence = "目标文件已存在且内容不同，归属未由管理器拥有；替换前必须确认。",
                Candidates =
                [
                    new ConflictCandidate
                    {
                        Path = op.RelativePath, Sha256 = op.BeforeSha256 ?? "", IsInstalled = true
                    },
                    new ConflictCandidate
                    {
                        Path = op.RelativePath, Sha256 = op.AfterSha256 ?? "", SourceId = op.SourceId ?? "",
                        ComponentId = op.ComponentId ?? ""
                    }
                ],
                Blocking = !selection.AllowDafixLoaderReplacement,
                ChosenSha256 = selection.AllowDafixLoaderReplacement ? op.AfterSha256 : null,
                Decision = selection.AllowDafixLoaderReplacement ? "replace-confirmed" : null,
                Message = isLoader
                    ? "现有 dinput8.dll 与 DAFix 包不同；可能是其他 ASI loader，默认阻止替换。"
                    : $"现有 {Path.GetFileName(op.RelativePath)} 与专用配方不同，需先查明归属。"
            };
            plan.Conflicts.Add(conflict);
            if (conflict.Blocking)
                plan.Blockers.Add(new PlanBlocker
                {
                    Code = isLoader ? "DAFIX_LOADER_CONFLICT" : "DAFIX_EXISTING_FILE",
                    Message = conflict.Message,
                    RelativePath = op.RelativePath,
                    ConflictId = id,
                    CanOverride = true,
                    Details = "确认来源与兼容性后，可显式勾选允许替换；原文件会先备份并进入撤销记录。"
                });
        }
    }

    private static void DetectTargetConflicts(AppProfile profile, InventorySnapshot inventory,
        DeploymentPlan plan, SelectionRequest selection)
    {
        foreach (var group in plan.FileOps.GroupBy(o => (o.Root, Path: o.RelativePath.ToLowerInvariant())))
        {
            var ops = group.ToList();
            if (ops.Select(o => o.AfterSha256).Distinct(StringComparer.OrdinalIgnoreCase).Count() <= 1)
                continue;
            var id = "tgt-" + Hashing.Sha256Text(group.Key.Root + "|" + group.Key.Path)[..12];
            var conflict = new PlanConflict
            {
                ConflictId = id,
                Kind = "target_collision",
                Scope = group.Key.Root.ToString(),
                ResourceKey = group.Key.Path,
                RelativePath = ops[0].RelativePath,
                PriorityKnown = true,
                PriorityEvidence = "两个组件写入完全相同的目标路径，属于确定写冲突。",
                Candidates = ops.Select(o => new ConflictCandidate
                {
                    Path = o.RelativePath,
                    Sha256 = o.AfterSha256 ?? "",
                    SourceId = o.SourceId ?? "",
                    ComponentId = o.ComponentId ?? "",
                    Length = o.Length
                }).ToList(),
                Blocking = true,
                Message = $"多个组件要写同一文件：{ops[0].RelativePath}"
            };
            ApplyResolution(conflict, selection);
            plan.Conflicts.Add(conflict);
            if (!conflict.Blocking)
            {
                var chosen = ops.FirstOrDefault(o =>
                    string.Equals(o.AfterSha256, conflict.ChosenSha256, StringComparison.OrdinalIgnoreCase));
                if (chosen is not null)
                {
                    var remove = ops.Where(o => !ReferenceEquals(o, chosen)).ToList();
                    foreach (var r in remove) plan.FileOps.Remove(r);
                }
            }
            else
            {
                plan.Blockers.Add(new PlanBlocker
                {
                    Code = "TARGET_COLLISION",
                    Message = conflict.Message,
                    RelativePath = conflict.RelativePath,
                    ConflictId = id,
                    CanOverride = true
                });
            }
        }
    }

    private static void ApplyTargetConflictDecisions(AppProfile profile, InventorySnapshot inventory,
        DeploymentPlan plan, SelectionRequest selection)
    {
        // Decisions are applied while the conflict is created. This method intentionally left
        // for a future UI pass; keeping the call site documents the ordering contract.
    }

    private static void DetectProtectedResourceConflicts(InventorySnapshot inventory,
        DeploymentPlan plan, SelectionRequest selection)
    {
        var names = inventory.ProtectedResourceNames.ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (names.Count == 0) return;
        foreach (var op in plan.FileOps.Where(o => o.Root == RootKind.User).ToList())
        {
            var name = Path.GetFileName(op.RelativePath);
            if (!names.Contains(name)) continue;
            var existing = inventory.Files.Where(f => f.IsProtected && f.Root == RootKind.User &&
                string.Equals(Path.GetFileName(f.RelativePath), name, StringComparison.OrdinalIgnoreCase)).ToList();
            if (existing.Count == 0) continue;
            if (existing.Any(f => string.Equals(f.RelativePath, op.RelativePath,
                    StringComparison.OrdinalIgnoreCase)) &&
                string.Equals(existing.First().Sha256, op.AfterSha256, StringComparison.OrdinalIgnoreCase))
                continue;
            var id = "prot-" + Hashing.Sha256Text(name + "|" + op.AfterSha256)[..12];
            if (plan.Conflicts.Any(c => c.ConflictId == id)) continue;
            var conflict = new PlanConflict
            {
                ConflictId = id,
                Kind = "protected_resource",
                Scope = "USER/language",
                ResourceKey = name,
                RelativePath = op.RelativePath,
                PriorityKnown = false,
                PriorityEvidence = "现有汉化资源未由管理器拥有，无法证明可安全替换或并存。",
                Candidates = existing.Select(f => new ConflictCandidate
                {
                    Path = f.RelativePath, Sha256 = f.Sha256 ?? "", IsInstalled = true, Length = f.Length
                }).Append(new ConflictCandidate
                {
                    Path = op.RelativePath, Sha256 = op.AfterSha256 ?? "", SourceId = op.SourceId ?? "",
                    ComponentId = op.ComponentId ?? "", Length = op.Length
                }).ToList(),
                Blocking = !selection.AllowProtectedOverride,
                ChosenSha256 = selection.AllowProtectedOverride ? op.AfterSha256 : null,
                Message = $"资源名与未接管的私人汉化冲突：{name}。默认保留现有文件。"
            };
            plan.Conflicts.Add(conflict);
            if (conflict.Blocking)
            {
                plan.Blockers.Add(new PlanBlocker
                {
                    Code = "PROTECTED_RESOURCE",
                    Message = conflict.Message,
                    RelativePath = op.RelativePath,
                    ConflictId = id,
                    CanOverride = true,
                    Details = "如确认要改用另一个汉化，请先在语言页明确选择，或手动备份并移走旧汉化。"
                });
            }
            else
            {
                plan.RequiresProtectedOverride = true;
                plan.Notes.Add($"用户明确确认与受保护汉化同名资源并存：{name}。未删除任何现有私人文件。");
            }
        }
    }

    private static void DetectResourceConflicts(InventorySnapshot inventory, DeploymentPlan plan,
        SelectionRequest selection)
    {
        var groups = plan.FileOps.Where(o => o.Root == RootKind.User && !string.IsNullOrEmpty(o.AfterSha256))
            .GroupBy(o => Path.GetFileName(o.RelativePath), StringComparer.OrdinalIgnoreCase)
            .ToList();
        foreach (var group in groups)
        {
            var name = group.Key;
            if (string.IsNullOrEmpty(name)) continue;
            var ops = group.ToList();
            var targetPaths = ops.Select(o => o.RelativePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
            foreach (var removed in plan.FileOps.Where(o => o.Root == RootKind.User &&
                                                            o.Action == FileAction.Remove))
                targetPaths.Add(removed.RelativePath);
            var candidates = new List<ConflictCandidate>();
            foreach (var op in ops)
                candidates.Add(new ConflictCandidate
                {
                    Path = op.RelativePath, Sha256 = op.AfterSha256 ?? "", SourceId = op.SourceId ?? "",
                    ComponentId = op.ComponentId ?? "", Length = op.Length
                });
            foreach (var f in inventory.Files.Where(f => f.Root == RootKind.User &&
                         string.Equals(Path.GetFileName(f.RelativePath), name, StringComparison.OrdinalIgnoreCase) &&
                         !targetPaths.Contains(f.RelativePath)))
            {
                candidates.Add(new ConflictCandidate
                {
                    Path = f.RelativePath, Sha256 = f.Sha256 ?? "", IsInstalled = true, Length = f.Length
                });
            }
            // 模组自带的文本表在 AddIns 下，汉化用 override 里的同名文本表盖过它：这是游戏的正常做法，不算冲突。
            if (candidates.Any(c => !AddInText.IsAddInText(c.Path)))
                candidates.RemoveAll(c => AddInText.IsAddInText(c.Path));
            if (candidates.Count <= 1) continue;
            var distinct = candidates.Select(c => c.Sha256).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var id = "res-" + Hashing.Sha256Text(name + "|" + string.Join("|",
                distinct.OrderBy(x => x, StringComparer.OrdinalIgnoreCase)))[..12];
            if (plan.Conflicts.Any(c => c.ResourceKey.Equals(name, StringComparison.OrdinalIgnoreCase) &&
                                        c.Kind is "resource_content" or "same_copy"))
                continue;
            var samePackage = ops.Select(o => o.SourceId).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1 &&
                              ops.Count > 1;
            var conflict = new PlanConflict
            {
                ConflictId = id,
                Kind = distinct.Count == 1 ? "same_copy" : samePackage
                    ? "intra_package_same_name" : "resource_content",
                Scope = "USER/override",
                ResourceKey = name,
                RelativePath = ops[0].RelativePath,
                PriorityKnown = false,
                PriorityEvidence = "不同子目录的同名资源；附件说明 Steam 终极版同级读取顺序无法由目录名证明。",
                Candidates = candidates.DistinctBy(c => c.Path + "|" + c.Sha256,
                    StringComparer.OrdinalIgnoreCase).ToList(),
                Blocking = distinct.Count > 1,
                Message = distinct.Count == 1
                    ? $"同名且内容相同：{name}（相同副本，不静默去重）"
                    : samePackage
                        ? $"同一压缩包内同名异内容：{name}；不能按压缩包顺序取最后一个。"
                        : $"跨目录/跨组件同名异内容：{name}；游戏读取优先级未知。"
            };
            if (conflict.Blocking) ApplyResolution(conflict, selection);
            plan.Conflicts.Add(conflict);
            if (conflict.Blocking && string.IsNullOrEmpty(conflict.ChosenSha256))
            {
                plan.Blockers.Add(new PlanBlocker
                {
                    Code = "CONFLICT_UNRESOLVED",
                    Message = conflict.Message,
                    RelativePath = conflict.RelativePath,
                    ConflictId = id,
                    CanOverride = true,
                    Details = "请选择要使用的内容哈希，或明确保留现有安装。不能宣称拖拽排序会改变游戏加载规则。"
                });
            }
        }
    }

    private static void ApplyResourceConflictDecisions(InventorySnapshot inventory,
        DeploymentPlan plan, SelectionRequest selection)
    {
        foreach (var conflict in plan.Conflicts.Where(c => c.Kind is "resource_content" or "same_copy"
                                                          or "protected_resource" or "intra_package_same_name"))
        {
            if (string.IsNullOrEmpty(conflict.ChosenSha256)) continue;
            var chosen = conflict.ChosenSha256;
            var installedWins = conflict.Candidates.Any(c => c.IsInstalled &&
                string.Equals(c.Sha256, chosen, StringComparison.OrdinalIgnoreCase));
            var name = conflict.ResourceKey;
            var toRemove = plan.FileOps.Where(o => o.Root == RootKind.User &&
                string.Equals(Path.GetFileName(o.RelativePath), Path.GetFileName(name),
                    StringComparison.OrdinalIgnoreCase) &&
                !AddInText.IsAddInText(o.RelativePath) &&
                !string.Equals(o.AfterSha256, chosen, StringComparison.OrdinalIgnoreCase)).ToList();
            foreach (var op in toRemove)
            {
                // 落选版本已经装在磁盘上（NoOp = 现有文件与它一致）：不能只是“不再部署”，
                // 否则旧副本留在原处，两份同名资源同时生效（读取顺序未知）。改为本事务内可撤销地移出。
                var onDisk = op.Action == FileAction.NoOp ? inventory.Files.FirstOrDefault(f =>
                    f.Root == op.Root && string.Equals(f.RelativePath, op.RelativePath,
                        StringComparison.OrdinalIgnoreCase)) : null;
                if (onDisk is { IsManaged: true, IsProtected: false } &&
                    !string.Equals(onDisk.Sha256, chosen, StringComparison.OrdinalIgnoreCase))
                {
                    op.Action = FileAction.Remove;
                    op.BeforeSha256 = onDisk.Sha256;
                    op.AfterSha256 = null;
                    op.PreexistingIdentical = false;
                    op.SupersedesOwnership = true;
                    op.ComponentId = "conflict-cleanup";
                    op.SourceId = null;
                    op.SourcePath = null;
                    op.SourceMember = null;
                    op.Note = "同名资源已选定另一版本；移出这份旧副本，可随事务撤销。";
                    plan.Notes.Add($"已将落选的旧副本纳入可撤销移出：{op.RelativePath}");
                    continue;
                }
                plan.FileOps.Remove(op);
            }
            if (installedWins)
            {
                var matchingNew = plan.FileOps.Where(o => o.Root == RootKind.User &&
                    string.Equals(Path.GetFileName(o.RelativePath), Path.GetFileName(name),
                        StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(o.AfterSha256, chosen, StringComparison.OrdinalIgnoreCase)).ToList();
                foreach (var op in matchingNew) plan.FileOps.Remove(op);
                plan.Notes.Add($"资源“{name}”选择保留现有内容，未部署同名新文件。");
                conflict.Blocking = false;
                conflict.Decision = "keep-existing";
                plan.Blockers.RemoveAll(b => b.ConflictId == conflict.ConflictId);
                continue;
            }

            // Chosen content is a new resource. Existing same-name files in other override
            // directories cannot be silently left active unless we can prove priority. The
            // only safe automatic cleanup is a manager-owned, exclusively-owned file that
            // belongs to a component in this same plan; that removal goes through the same
            // transaction and is undoable.
            var blocked = false;
            foreach (var candidate in conflict.Candidates.Where(c => c.IsInstalled &&
                         !string.Equals(c.Sha256, chosen, StringComparison.OrdinalIgnoreCase)))
            {
                var file = inventory.Files.FirstOrDefault(f => f.Root == RootKind.User &&
                    string.Equals(f.RelativePath, candidate.Path, StringComparison.OrdinalIgnoreCase));
                if (file is null) continue;
                if (file.IsProtected || conflict.Kind == "protected_resource")
                {
                    // Explicit protected-resource coexistence remains a separate confirmed
                    // decision; never remove an unknown private translation here.
                    if (!selection.AllowProtectedOverride)
                    {
                        blocked = true;
                        plan.Blockers.Add(new PlanBlocker
                        {
                            Code = "PROTECTED_RESOURCE",
                            Message = $"旧同名资源受保护，不能静默移出：{file.RelativePath}",
                            RelativePath = file.RelativePath,
                            ConflictId = conflict.ConflictId,
                            CanOverride = true
                        });
                    }
                    continue;
                }
                if (!file.IsManaged)
                {
                    blocked = true;
                    plan.Blockers.Add(new PlanBlocker
                    {
                        Code = "UNMANAGED_RESOURCE_COEXISTS",
                        Message = "选择了新同名资源，但另一个 override 目录中的旧文件未由管理器拥有；" +
                                  "读取顺序未知，不能静默移出。请手动备份/移走旧文件，或改选保留现有。",
                        RelativePath = file.RelativePath,
                        ConflictId = conflict.ConflictId,
                        CanOverride = false
                    });
                    continue;
                }
                var owners = file.OwnedComponentIds
                    .Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                var ownedByThisPlan = owners.Count > 0 && owners.All(o =>
                    plan.SelectedComponents.Contains(o, StringComparer.OrdinalIgnoreCase));
                // 拥有它的组件都在本次计划里时可以移出（多次安装同一组件会留下多个事务号，这不影响撤销）。
                if (!ownedByThisPlan)
                {
                    blocked = true;
                    plan.Blockers.Add(new PlanBlocker
                    {
                        Code = "SHARED_RESOURCE_CONFLICT",
                        Message = "这个旧文件属于本次没有选中的组件，不能在这次安装里移出。" +
                                  "请到「整合包」页把相关组件一起选上再生成预览。",
                        RelativePath = file.RelativePath,
                        ConflictId = conflict.ConflictId,
                        CanOverride = false,
                        Details = "拥有组件：" + string.Join("、", owners) +
                                  "；事务数：" + file.OwnedTransactionIds.Count
                    });
                    continue;
                }
                if (plan.FileOps.Any(o => o.Root == file.Root &&
                                          o.RelativePath.Equals(file.RelativePath,
                                              StringComparison.OrdinalIgnoreCase)))
                    continue;
                plan.FileOps.Add(new FileOperation
                {
                    OperationId = "conflict-clean-" + Hashing.Sha256Text(file.RelativePath)[..10],
                    Root = file.Root,
                    RelativePath = file.RelativePath,
                    Action = FileAction.Remove,
                    BeforeSha256 = file.Sha256,
                    AfterSha256 = null,
                    ComponentId = "conflict-cleanup",
                    Length = file.Length,
                    SupersedesOwnership = true,
                    Note = "用户选择新同名资源；移出管理器拥有的旧文件，可随事务撤销。"
                });
                plan.Notes.Add($"已将管理器拥有的旧同名资源纳入可撤销移出：{file.RelativePath}");
            }
            if (!blocked)
            {
                conflict.Blocking = false;
                conflict.Decision = "deploy";
                plan.Blockers.RemoveAll(b => b.ConflictId == conflict.ConflictId);
            }
            else
            {
                conflict.Blocking = true;
                conflict.Decision = null;
                plan.Notes.Add($"冲突“{name}”仍未解决；未静默移出未接管/共享旧资源。");
            }
        }
    }

    private static void AddDiscoveryConflicts(IReadOnlyList<SourcePackage> packages,
        DeploymentPlan plan, SelectionRequest selection)
    {
        foreach (var c in packages.SelectMany(p => p.DiscoveryConflicts))
        {
            if (plan.Conflicts.Any(x => x.ResourceKey.Equals(c.ResourceKey, StringComparison.OrdinalIgnoreCase) &&
                                        x.Kind is not "target_collision")) continue;
            var conflict = new PlanConflict
            {
                ConflictId = c.ConflictId,
                Kind = c.Kind,
                Scope = c.Scope,
                ResourceKey = c.ResourceKey,
                RelativePath = c.Candidates.FirstOrDefault()?.Path,
                PriorityKnown = false,
                PriorityEvidence = c.PriorityEvidence,
                Candidates = c.Candidates,
                Blocking = true,
                Message = c.Message
            };
            ApplyResolution(conflict, selection);
            plan.Conflicts.Add(conflict);
            if (conflict.Blocking)
                plan.Blockers.Add(new PlanBlocker
                {
                    Code = "INTRA_PACKAGE_CONFLICT",
                    Message = c.Message,
                    RelativePath = conflict.RelativePath,
                    ConflictId = conflict.ConflictId,
                    CanOverride = true
                });
        }
    }

    private static void ApplyResolution(PlanConflict conflict, SelectionRequest selection)
    {
        string? chosen = null;
        if (selection.ConflictResolutions.TryGetValue(conflict.ConflictId, out var byId)) chosen = byId;
        else if (selection.ConflictResolutions.TryGetValue(conflict.ResourceKey, out var byResource))
            chosen = byResource;
        if (string.IsNullOrWhiteSpace(chosen)) return;
        chosen = chosen.Trim();
        if (chosen.Equals("keep-existing", StringComparison.OrdinalIgnoreCase))
        {
            var installed = conflict.Candidates.FirstOrDefault(c => c.IsInstalled);
            if (installed is not null)
            {
                conflict.ChosenSha256 = installed.Sha256;
                conflict.Decision = "keep-existing";
                conflict.Blocking = false;
            }
            return;
        }
        var match = conflict.Candidates.FirstOrDefault(c =>
            string.Equals(c.Sha256, chosen, StringComparison.OrdinalIgnoreCase));
        if (match is null) return;
        conflict.ChosenSha256 = match.Sha256;
        conflict.Decision = match.IsInstalled ? "keep-existing" : "deploy";
        conflict.Blocking = false;
    }

    /// <summary>
    /// 模组条目“挂”在某个 DLC 战役上（ExtendedModuleUID=DAO_PRC_…）时，如果那个 DLC 没登记，
    /// 游戏会悄悄不加载这一部分。这里不阻止安装，只给出白话提示。
    /// </summary>
    private static readonly Dictionary<string, string> CampaignNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["DAO_PRC_EP_1"] = "觉醒", ["DAO_PRC_LEL"] = "莉莉安娜之歌", ["DAO_PRC_GIB"] = "阿姆加拉克魔像",
        ["DAO_PRC_STR"] = "石之囚徒", ["DAO_PRC_DRK"] = "暗裔编年史", ["DAO_PRC_CP_1"] = "重返奥斯塔加",
        ["DAO_PRC_CP_2"] = "守护者要塞", ["DAO_PRC_NRX_1"] = "猎巫行动"
    };

    private static void CheckCampaignDependencies(AppProfile profile, InventorySnapshot inventory,
        List<SelectedComponent> selected, DeploymentPlan plan)
    {
        var registered = new HashSet<string>(inventory.AddIns.Select(a => a.Key.Uid), StringComparer.OrdinalIgnoreCase);
        foreach (var s in selected)
            foreach (var a in s.Component.AddIns) registered.Add(a.Key.Uid);
        var reported = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var s in selected)
        {
            foreach (var a in s.Component.AddIns)
            {
                var campaign = a.Key.ExtendedModuleUid;
                if (string.IsNullOrWhiteSpace(campaign) ||
                    campaign.Equals("Single Player", StringComparison.OrdinalIgnoreCase) ||
                    campaign.Equals("core", StringComparison.OrdinalIgnoreCase) ||
                    registered.Contains(campaign) || !reported.Add(a.Key.Uid + "|" + campaign))
                    continue;
                var inGameFolder = Directory.Exists(Path.Combine(profile.GameRoot, "addins", campaign));
                var modName = string.IsNullOrWhiteSpace(a.Name) ? a.Key.Uid : a.Name;
                var dlc = CampaignNames.TryGetValue(campaign, out var zh) ? $"《{zh}》" : campaign;
                plan.Notes.Add(inGameFolder
                    ? $"未登记的 DLC：模组「{modName}」有一部分用于{dlc}，这个 DLC 在游戏目录里但没有登记，" +
                      "这一部分暂时不会生效。可在首页点「一键登记」。"
                    : $"未登记的 DLC：模组「{modName}」有一部分用于{dlc}，你的游戏里没有这个 DLC，" +
                      "这一部分不会生效；其余部分照常使用。");
            }
        }
    }

    private static void BuildXmlPlan(AppProfile profile, InventorySnapshot inventory,
        List<SelectedComponent> selected, DeploymentPlan plan)
    {
        var registrations = selected.SelectMany(s => s.Component.AddIns.Select(a =>
                new { Registration = a, s.Component }))
            .Select(x =>
            {
                var clone = new AddInRegistration
                {
                    Key = new AddInKey(x.Registration.Key.Uid, x.Registration.Key.ExtendedModuleUid),
                    Name = x.Registration.Name,
                    Enabled = x.Registration.Enabled,
                    State = x.Registration.State,
                    Priority = x.Registration.Priority,
                    Format = x.Registration.Format,
                    RegistrationXml = x.Registration.RegistrationXml,
                    SourceId = x.Component.SourceId
                };
                return new { Registration = clone, Component = x.Component };
            }).ToList();
        if (registrations.Count == 0) return;
        AddInDocument doc;
        try
        {
            doc = AddInDocument.Load(Path.Combine(profile.UserRoot, "Settings", "AddIns.xml"));
        }
        catch (Exception ex)
        {
            plan.Blockers.Add(new PlanBlocker
            {
                Code = "ADDINS_XML_INVALID",
                Message = "AddIns.xml 无法安全解析，拒绝修改。",
                Details = ex.Message
            });
            return;
        }
        var unique = new Dictionary<string, AddInRegistration>(StringComparer.OrdinalIgnoreCase);
        foreach (var r in registrations)
        {
            var key = r.Registration.Key.Uid.ToUpperInvariant() + "\u001F" +
                      r.Registration.Key.ExtendedModuleUid.ToUpperInvariant();
            if (unique.TryGetValue(key, out var existing))
            {
                if (!string.Equals(existing.RegistrationXml, r.Registration.RegistrationXml,
                        StringComparison.Ordinal) || existing.Enabled != r.Registration.Enabled)
                {
                    plan.Blockers.Add(new PlanBlocker
                    {
                        Code = "ADDIN_KEY_AMBIGUOUS",
                        Message = $"不同来源对复合键给出了不同注册内容：{r.Registration.Key.Display}",
                        Details = "需要显式合并或拒绝，不能折叠。"
                    });
                }
                continue;
            }
            unique[key] = r.Registration;
            var matches = doc.Entries.Where(e => e.Key.Equals(r.Registration.Key)).Take(2).ToList();
            if (matches.Count > 1)
            {
                plan.Blockers.Add(new PlanBlocker
                {
                    Code = "ADDIN_KEY_DUPLICATE",
                    RelativePath = "Settings/AddIns.xml",
                    Message = $"现有注册包含重复的模组＋战役键：{r.Registration.Key.Display}。"
                });
                continue;
            }
            var exists = matches.FirstOrDefault();
            var op = new XmlOperation
            {
                OperationId = "xml-" + Hashing.Sha256Text(key)[..12],
                Key = r.Registration.Key,
                BeforeExists = exists is not null,
                BeforeEnabled = exists?.Enabled ?? false,
                AfterExists = true,
                AfterEnabled = r.Registration.Enabled,
                RegistrationXml = r.Registration.RegistrationXml,
                SourceId = r.Component.SourceId,
                ComponentId = r.Component.ComponentId,
                Note = exists is null ? "新增注册项" : "仅按复合键切换 Enabled，保留其它属性与节点。"
            };
            plan.XmlOps.Add(op);
        }
        try
        {
            var bytes = doc.Project(plan.XmlOps, out var beforeSha, out var changed);
            var afterSha = Hashing.Sha256Bytes(bytes);
            plan.XmlFiles.Add(new XmlFileProjection
            {
                RelativePath = "Settings/AddIns.xml",
                FileExists = doc.FileExisted,
                BeforeSha256 = beforeSha,
                ProjectedAfterSha256 = afterSha,
                ProjectedAfterBase64 = Convert.ToBase64String(bytes),
                Changed = changed
            });
        }
        catch (Exception ex)
        {
            plan.Blockers.Add(new PlanBlocker
            {
                Code = "ADDINS_XML_INVALID",
                Message = "无法生成 AddIns.xml 事务投影，已阻止应用。",
                Details = ex.Message
            });
        }
    }

    private static void ComputeDiskRequirement(AppProfile profile, InventorySnapshot inventory,
        DeploymentPlan plan)
    {
        var bytes = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        var dataVolume = FileSystemUtil.CanonicalVolume(profile.DataRoot);
        void Add(string volume, long value)
        {
            if (value <= 0) return;
            bytes[volume] = bytes.GetValueOrDefault(volume) + value;
        }
        foreach (var op in plan.FileOps.Where(o => o.Action is FileAction.Add or FileAction.Replace))
        {
            var root = op.Root == RootKind.User ? profile.UserRoot : profile.GameRoot;
            Add(FileSystemUtil.CanonicalVolume(root), op.Length);
            Add(dataVolume, op.Length); // private staging
            if (op.Action == FileAction.Replace && op.BeforeSha256 is not null)
                Add(dataVolume, op.Length); // verified backup
        }
        foreach (var xml in plan.XmlFiles.Where(x => x.Changed))
        {
            var target = Path.Combine(profile.UserRoot, xml.RelativePath);
            Add(FileSystemUtil.CanonicalVolume(profile.UserRoot),
                Convert.FromBase64String(xml.ProjectedAfterBase64 ?? "").LongLength);
            Add(dataVolume, Convert.FromBase64String(xml.ProjectedAfterBase64 ?? "").LongLength);
            if (xml.FileExists)
                Add(dataVolume, new FileInfo(target).Length);
        }
        plan.BytesRequiredByVolume = bytes;
    }
}
