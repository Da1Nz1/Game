using DaoModManager.Core.Models;
using DaoModManager.Core.Planning;
using DaoModManager.Core.Util;

namespace DaoModManager.Core.AddIns;

public sealed class AddInToggleService
{
    public DeploymentPlan BuildTogglePlan(AppProfile profile, InventorySnapshot inventory,
        IEnumerable<AddInKey> keys, bool enable)
    {
        var plan = new DeploymentPlan
        {
            Kind = "addin-toggle",
            ProfileId = profile.ProfileId,
            Title = (enable ? "启用 AddIn" : "停用 AddIn"),
            LanguageMode = LanguageModeIds.KeepExisting
        };
        AddInDocument doc;
        try
        {
            doc = AddInDocument.Load(Path.Combine(profile.UserRoot, "Settings", "AddIns.xml"));
        }
        catch (Exception ex)
        {
            plan.Blockers.Add(new PlanBlocker
            {
                Code = "ADDINS_XML_INVALID", Message = "AddIns.xml 无法安全解析。", Details = ex.Message
            });
            return plan;
        }
        foreach (var key in keys.Distinct())
        {
            var entry = doc.Entries.FirstOrDefault(e => e.Key.Equals(key));
            if (entry is null)
            {
                plan.Blockers.Add(new PlanBlocker
                {
                    Code = "ADDIN_NOT_FOUND",
                    Message = $"AddIns.xml 中不存在复合键：{key.Display}",
                    RelativePath = "Settings/AddIns.xml"
                });
                continue;
            }
            if (entry.Enabled == enable) continue;
            plan.XmlOps.Add(new XmlOperation
            {
                OperationId = "toggle-" + Hashing.Sha256Text(key.Uid + "|" + key.ExtendedModuleUid)[..12],
                Key = new AddInKey(key.Uid, key.ExtendedModuleUid),
                BeforeExists = true,
                BeforeEnabled = entry.Enabled,
                AfterExists = true,
                AfterEnabled = enable,
                RegistrationXml = entry.RegistrationXml,
                ComponentId = "addin-toggle",
                Note = "仅切换该复合键的 Enabled；不改 Priority、State 或其他属性。"
            });
        }
        if (plan.XmlOps.Count == 0)
        {
            plan.Blockers.Add(new PlanBlocker
            {
                Code = "ADDIN_NO_CHANGES", Message = "目标注册项已经是所选状态。"
            });
            return plan;
        }
        try
        {
            var bytes = doc.Project(plan.XmlOps, out var beforeSha, out var changed);
            plan.XmlFiles.Add(new XmlFileProjection
            {
                RelativePath = "Settings/AddIns.xml",
                FileExists = doc.FileExisted,
                BeforeSha256 = beforeSha,
                ProjectedAfterSha256 = Hashing.Sha256Bytes(bytes),
                ProjectedAfterBase64 = Convert.ToBase64String(bytes),
                Changed = changed
            });
        }
        catch (Exception ex)
        {
            plan.Blockers.Add(new PlanBlocker
            {
                Code = "ADDINS_XML_INVALID", Message = "无法生成 XML 投影。", Details = ex.Message
            });
        }
        PlanFingerprint.Apply(plan, profile);
        return plan;
    }
}
