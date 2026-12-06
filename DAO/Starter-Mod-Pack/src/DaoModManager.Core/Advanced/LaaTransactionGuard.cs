using DaoModManager.Core.Detection;
using DaoModManager.Core.Models;
using DaoModManager.Core.Util;

namespace DaoModManager.Core.Advanced;

/// <summary>
/// Final-write guard for the 4GB/LAA recipe. It is intentionally repeated at transaction
/// preflight and immediately before the atomic replace. The plan's evidence must still be
/// present in the durable verification catalog with SteamVerified=true.
/// </summary>
public sealed class LaaCommitException : Exception
{
    public string Code { get; }
    public LaaCommitException(string code, string message) : base(message) => Code = code;
}

public static class LaaTransactionGuard
{
    public sealed class Result
    {
        public bool Valid { get; init; }
        public string Code { get; init; } = "";
        public string Message { get; init; } = "";
        public static Result Ok() => new() { Valid = true };
        public static Result Fail(string code, string message) =>
            new() { Valid = false, Code = code, Message = message };
    }

    public static Result Validate(DeploymentPlan plan, AppProfile profile,
        string? sourcePath = null, string? targetPath = null)
    {
        if (!string.Equals(plan.Kind, LaaService.RecipeId, StringComparison.OrdinalIgnoreCase))
            return Result.Fail("LAA_PLAN_INVALID", "不是 LAA 专用事务。");
        if (plan.FileOps.Count != 1 || plan.XmlFiles.Any(x => x.Changed))
            return Result.Fail("LAA_PLAN_INVALID", "LAA 事务只允许一个主程序文件操作。");
        var op = plan.FileOps[0];
        if (op.Root != RootKind.Game ||
            !op.RelativePath.Equals(LaaService.ExeRelativePath, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(op.ComponentId, LaaService.RecipeId, StringComparison.OrdinalIgnoreCase) ||
            op.Action != FileAction.Replace)
            return Result.Fail("LAA_PLAN_INVALID", "LAA 事务目标/动作超出专用白名单。");
        if (plan.LaaVerification is null || plan.LaaVerification.SteamVerified != true ||
            string.IsNullOrWhiteSpace(plan.LaaVerification.Evidence))
            return Result.Fail("LAA_EVIDENCE_INVALID", "计划缺少可审计的 Steam 实机验证记录。");
        var catalog = LaaService.LoadCatalog(profile.DataRoot);
        var record = catalog.Builds.FirstOrDefault(v =>
            v.SteamVerified &&
            string.Equals(v.Id, plan.LaaVerification.Id, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(v.OriginalSha256, plan.LaaVerification.OriginalSha256,
                StringComparison.OrdinalIgnoreCase) &&
            string.Equals(v.PatchedSha256, plan.LaaVerification.PatchedSha256,
                StringComparison.OrdinalIgnoreCase) &&
            string.Equals(v.Build, plan.LaaVerification.Build, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(v.Evidence, plan.LaaVerification.Evidence, StringComparison.Ordinal));
        if (record is null)
            return Result.Fail("LAA_EVIDENCE_INVALID",
                "当前配置的持久验证库没有匹配的 SteamVerified 记录；拒绝最终写入。");
        if (!Hashing.IsHexSha256(record.OriginalSha256) || !Hashing.IsHexSha256(record.PatchedSha256))
            return Result.Fail("LAA_EVIDENCE_INVALID", "验证记录哈希格式无效。");
        var steamReplace = record.AllowEncryptedSteamTarget;
        if ((!steamReplace &&
             !string.Equals(op.BeforeSha256, record.OriginalSha256, StringComparison.OrdinalIgnoreCase)) ||
            !string.Equals(op.AfterSha256, record.PatchedSha256, StringComparison.OrdinalIgnoreCase))
            return Result.Fail("LAA_EVIDENCE_INVALID", "计划前后哈希与验证记录不一致。");

        var resolvedTarget = targetPath ?? Path.Combine(profile.GameRoot,
            op.RelativePath.Replace('/', Path.DirectorySeparatorChar));
        var resolvedSource = sourcePath ?? op.SourcePath;
        if (string.IsNullOrWhiteSpace(resolvedSource) || !File.Exists(resolvedSource))
            return Result.Fail("LAA_SOURCE_MISSING", "替换源文件不存在。");
        if (!File.Exists(resolvedTarget))
            return Result.Fail("LAA_TARGET_MISSING", "当前主程序不存在。");
        var target = PeInspector.Inspect(resolvedTarget);
        var source = PeInspector.Inspect(resolvedSource);
        if (target.LargeAddressAware == true)
            return Result.Fail("LAA_ALREADY_ENABLED", "当前主程序已经开启 LAA；不需要写入。");
        if (target.LargeAddressAware != false || source.LargeAddressAware != true)
            return Result.Fail("LAA_PE_STATE_INVALID", "目标/候选 LAA 状态不符合预期。");
        if (!string.Equals(source.Sha256, record.PatchedSha256, StringComparison.OrdinalIgnoreCase))
            return Result.Fail("LAA_HASH_MISMATCH", "候选在最终写入前发生变化。");
        if (steamReplace)
        {
            // Encrypted Steam EXE: its exact bytes are unknown, so the target must still be the
            // file seen at preview time; the written bytes are fixed to the verified 4GB build.
            if (!string.Equals(target.Sha256, op.BeforeSha256, StringComparison.OrdinalIgnoreCase))
                return Result.Fail("LAA_HASH_MISMATCH", "当前主程序在预览后发生变化。");
            if (!record.MatchesPatchedFile(source))
                return Result.Fail("LAA_BUILD_MISMATCH", "候选构建身份与验证记录不一致。");
            return Result.Ok();
        }
        if (!string.Equals(target.Sha256, record.OriginalSha256, StringComparison.OrdinalIgnoreCase))
            return Result.Fail("LAA_HASH_MISMATCH", "目标在最终写入前发生变化。");
        if (!record.MatchesOriginal(target) || !record.MatchesPatchedFile(source))
            return Result.Fail("LAA_BUILD_MISMATCH", "目标或候选构建身份与验证记录不一致。");
        if (!string.Equals(source.FileVersion, target.FileVersion, StringComparison.OrdinalIgnoreCase) ||
            source.PeTimestamp != target.PeTimestamp || source.Length != target.Length)
            return Result.Fail("LAA_BUILD_MISMATCH", "候选/目标的版本、时间戳或大小不一致。");
        var diff = LaaPeVerifier.ValidateOnlyLaaBit(resolvedTarget, resolvedSource);
        return diff.Valid ? Result.Ok() : Result.Fail("LAA_UNEXPECTED_BYTES", diff.Message);
    }
}
