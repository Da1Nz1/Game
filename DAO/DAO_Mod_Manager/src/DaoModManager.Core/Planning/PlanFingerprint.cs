using System.Text.Json;
using DaoModManager.Core.Models;
using DaoModManager.Core.Util;

namespace DaoModManager.Core.Planning;

public static class PlanFingerprint
{
    public static string Compute(DeploymentPlan plan, AppProfile? profile = null)
    {
        var payload = new
        {
            schema = 1,
            algorithm = "plan-sha256-v1",
            plan.ProfileId,
            GameRoot = profile?.GameRoot?.TrimEnd('\\').ToUpperInvariant(),
            UserRoot = profile?.UserRoot?.TrimEnd('\\').ToUpperInvariant(),
            plan.Kind,
            SourceHashes = plan.SourceHashes.OrderBy(x => x, StringComparer.OrdinalIgnoreCase),
            Selected = plan.SelectedComponents.OrderBy(x => x, StringComparer.OrdinalIgnoreCase),
            plan.LanguageMode,
            Files = plan.FileOps
                .OrderBy(o => o.Root).ThenBy(o => o.RelativePath, StringComparer.OrdinalIgnoreCase)
                .Select(o => new
                {
                    o.Root, o.RelativePath, o.Action, o.BeforeSha256, o.AfterSha256,
                    o.SourceId, o.ComponentId, o.Length
                }),
            Xml = plan.XmlOps.OrderBy(o => o.Key.Uid, StringComparer.OrdinalIgnoreCase)
                .ThenBy(o => o.Key.ExtendedModuleUid, StringComparer.OrdinalIgnoreCase)
                .Select(o => new
                {
                    Uid = o.Key.Uid.ToUpperInvariant(),
                    Campaign = o.Key.ExtendedModuleUid.ToUpperInvariant(),
                    o.BeforeExists, o.BeforeEnabled, o.AfterExists, o.AfterEnabled,
                    Registration = o.RegistrationXml
                }),
            XmlFiles = plan.XmlFiles.Select(x => new
            {
                x.RelativePath, x.FileExists, x.BeforeSha256, x.ProjectedAfterSha256, x.Changed
            }),
            Conflicts = plan.Conflicts.OrderBy(c => c.ConflictId, StringComparer.OrdinalIgnoreCase)
                .Select(c => new { c.ConflictId, c.Kind, c.ResourceKey, c.ChosenSha256, c.Blocking }),
            plan.RequiresDafixConsent,
            plan.RequiresProtectedOverride,
            LaaVerification = plan.LaaVerification is null ? null : new
            {
                plan.LaaVerification.Id,
                plan.LaaVerification.Release,
                plan.LaaVerification.Build,
                plan.LaaVerification.OriginalSha256,
                plan.LaaVerification.PatchedSha256,
                plan.LaaVerification.SteamVerified,
                plan.LaaVerification.Evidence
            }
        };
        return Hashing.Sha256Text(JsonSerializer.Serialize(payload, JsonDefaults.Compact));
    }

    public static void Apply(DeploymentPlan plan, AppProfile? profile = null)
    {
        plan.PlanFingerprint = Compute(plan, profile);
        plan.PlanId = "plan-" + plan.PlanFingerprint[..16];
    }
}
