using DaoModManager.Core.Models;
using DaoModManager.Core.Util;
using DaoModManager.Core.Sharing;

namespace DaoModManager.Core.Planning;

/// <summary>
/// 检查一个已装组件的文件是否都在游戏里。安装时某个同名文件改用了别的版本，这个组件就会缺文件；
/// 只要还剩一个文件在，旧逻辑就显示“已安装”，玩家会以为功能完整。
/// 整合包作者预先决定好的取舍（例如关闭队友伤害盖过 Dain 的同名脚本）不算缺失。
/// </summary>
public static class ComponentHealth
{
    public static List<string> MissingFiles(ComponentDefinition component, AppProfile profile,
        InventorySnapshot inventory, IReadOnlyCollection<PackConflictResolution> authorChoices)
    {
        var missing = new List<string>();
        foreach (var file in component.Files.Where(f => f.Root == RootKind.User))
        {
            var full = Path.Combine(profile.UserRoot, file.RelativeTarget.Replace('/', Path.DirectorySeparatorChar));
            // 文件在、内容不同：可能是玩家自己调过（例如字号配置器），不算缺失。
            if (File.Exists(full))
            {
                if (new FileInfo(full).Length == 0 && (file.Length > 0 || (file.Sha256 is not null && !string.Equals(file.Sha256, Hashing.Sha256Text(""), StringComparison.OrdinalIgnoreCase)))) missing.Add(file.RelativeTarget);
                continue;
            }
            var name = Path.GetFileName(file.RelativeTarget);
            var winners = inventory.Files.Where(f => f.Root == RootKind.User && f.Sha256 is not null &&
                    string.Equals(Path.GetFileName(f.RelativePath), name, StringComparison.OrdinalIgnoreCase))
                .Select(f => f.Sha256!).ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (winners.Contains(file.Sha256 ?? "")) continue; // 内容相同的副本已在别处
            var decidedByAuthor = authorChoices.Any(r => winners.Contains(r.ChosenSha256) &&
                r.Candidates.Contains(file.Sha256 ?? "", StringComparer.OrdinalIgnoreCase));
            if (!decidedByAuthor) missing.Add(file.RelativeTarget);
        }
        return missing;
    }

    /// <summary>玩家的选择会让哪些本次要装的组件缺文件（组件 ID → 缺几个）。作者预设的取舍不提醒。</summary>
    public static Dictionary<string, int> DroppedBy(IEnumerable<PlanConflict> conflicts,
        IReadOnlyDictionary<string, string> decisions)
    {
        var dropped = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var c in conflicts)
        {
            if (!decisions.TryGetValue(c.ConflictId, out var chosen) || string.IsNullOrWhiteSpace(chosen)) continue;
            if (string.Equals(chosen, c.ChosenSha256, StringComparison.OrdinalIgnoreCase)) continue;
            foreach (var id in c.Candidates.Where(x => !x.IsInstalled && x.ComponentId.Length > 0 &&
                             !string.Equals(x.Sha256, chosen, StringComparison.OrdinalIgnoreCase))
                         .Select(x => x.ComponentId).Distinct(StringComparer.OrdinalIgnoreCase))
                dropped[id] = dropped.GetValueOrDefault(id) + 1;
        }
        return dropped;
    }

    /// <summary>“其余都保留现有”：只处理还没决定的项，不改动已经选好的。</summary>
    public static void KeepRemainingInstalled(IEnumerable<PlanConflict> conflicts, IDictionary<string, string> decisions)
    {
        foreach (var c in conflicts)
        {
            if (decisions.TryGetValue(c.ConflictId, out var current) && !string.IsNullOrWhiteSpace(current)) continue;
            var installed = c.Candidates.FirstOrDefault(x => x.IsInstalled);
            if (installed is not null) decisions[c.ConflictId] = installed.Sha256;
        }
    }
}
