using DaoModManager.Core.Detection;
using DaoModManager.Core.Models;
using DaoModManager.Core.Planning;
using DaoModManager.Core.Util;

namespace DaoModManager.Core.Advanced;

public sealed class LaaService
{
    public const string RecipeId = "laa-4gb";
    public const string ExeRelativePath = "bin_ship/DAOrigins.exe";
    public const string GuidanceUrl = "https://ntcore.com/4gb-patch/";
    public const string ProtectedBuildUrl = "https://github.com/arastella625/DAORework";

    private readonly AppProfile _profile;
    private readonly LaaVerificationCatalog _catalog;
    private readonly ILaaPatchToolRunner _runner;
    private readonly IGameProcessProbe _gameProbe;

    public LaaService(AppProfile profile, LaaVerificationCatalog? catalog = null,
        ILaaPatchToolRunner? runner = null, IGameProcessProbe? gameProbe = null)
    {
        _profile = profile;
        _catalog = catalog ?? LoadCatalog(profile.DataRoot);
        _runner = runner ?? new ProcessLaaPatchToolRunner();
        _gameProbe = gameProbe ?? new WindowsGameProcessProbe();
    }

    public string ExePath => Path.Combine(_profile.GameRoot,
        ExeRelativePath.Replace('/', Path.DirectorySeparatorChar));

    public static LaaVerificationCatalog LoadCatalog(string dataRoot)
    {
        // Built-in records ship with the manager (real Steam launch evidence); a local
        // laa-verification.json can add more but never replaces them.
        var result = LoadEmbeddedCatalog();
        var path = Path.Combine(dataRoot, "laa-verification.json");
        if (!File.Exists(path)) return result;
        try
        {
            var local = FileSystemUtil.ReadJson<LaaVerificationCatalog>(path);
            if (local is not null)
            {
                foreach (var b in local.Builds.Where(b =>
                             result.Builds.All(e => !string.Equals(e.Id, b.Id, StringComparison.OrdinalIgnoreCase))))
                    result.Builds.Add(b);
                result.AllowAutoWriteWithoutSteamEvidence = local.AllowAutoWriteWithoutSteamEvidence;
            }
        }
        catch
        {
            // Ignore a broken local file; built-in records remain.
        }
        return result;
    }

    public static LaaVerificationCatalog LoadEmbeddedCatalog()
    {
        try
        {
            using var stream = typeof(LaaService).Assembly
                .GetManifestResourceStream("DaoModManager.Core.laa-verified-builds.json");
            if (stream is null) return new LaaVerificationCatalog();
            return System.Text.Json.JsonSerializer.Deserialize<LaaVerificationCatalog>(stream,
                       JsonDefaults.CamelCase) ?? new LaaVerificationCatalog();
        }
        catch
        {
            return new LaaVerificationCatalog();
        }
    }

    /// <summary>The verified community unencrypted EXE record, if any (for UI guidance).</summary>
    public LaaBuildVerification? SteamUnencryptedRecord =>
        _catalog.Builds.FirstOrDefault(b => b.SteamVerified && b.AllowEncryptedSteamTarget);

    /// <summary>
    /// Steam path: the player supplies the community unencrypted DAOrigins.exe. The manager
    /// checks its exact SHA-256 against the built-in record, sets only the LAA bit on a private
    /// copy, checks the result hash, and builds one guarded replacement plan. The candidate is
    /// never executed. The current (encrypted) Steam EXE is backed up by the transaction.
    /// </summary>
    public LaaPreparationResult PrepareFromUnencrypted(string candidatePath)
    {
        if (_gameProbe.IsGameRunning()) return Fail("GAME_RUNNING", "请先退出游戏。");
        var current = PeInspector.Inspect(ExePath);
        if (current.LargeAddressAware == true)
            return new LaaPreparationResult { Success = true, AlreadyEnabled = true, Message = "当前主程序已开启 4GB，无需操作。" };
        if (current.LargeAddressAware != false || current.Sha256 is null)
            return Fail("LAA_UNKNOWN", "当前主程序的状态无法识别。");
        if (!File.Exists(candidatePath))
            return Fail("LAA_CANDIDATE_MISSING", "找不到你选择的文件。");
        var candidate = PeInspector.Inspect(candidatePath);
        var record = _catalog.Builds.FirstOrDefault(v =>
            v.SteamVerified && v.AllowEncryptedSteamTarget && v.MatchesOriginal(candidate));
        if (record is null)
            return Fail("LAA_CANDIDATE_UNVERIFIED",
                "这个文件不是已验证的未加密主程序（校验码不符）。请从说明里的 Nexus 页面下载对应文件。");
        var copy = Path.Combine(_profile.DataRoot, "laa-staging", Guid.NewGuid().ToString("N"), "DAOrigins.exe");
        var prepared = false;
        try
        {
            FileSystemUtil.CopyFileDurable(candidatePath, copy, overwrite: false);
            if (!string.Equals(Hashing.Sha256File(copy), record.OriginalSha256, StringComparison.OrdinalIgnoreCase))
                return Fail("LAA_EXTERNAL_CHANGE", "文件在复制期间发生变化，请重试。");
            if (!SetLaaBit(copy))
                return Fail("LAA_UNKNOWN", "PE 头无效。");
            var diff = LaaPeVerifier.ValidateOnlyLaaBit(candidatePath, copy);
            var patched = PeInspector.Inspect(copy);
            if (!diff.Valid || !record.MatchesPatchedFile(patched))
                return Fail("LAA_PATCH_HASH_MISMATCH", "生成的 4GB 主程序与已验证记录不一致，已停止。");
            prepared = true;
            return new LaaPreparationResult
            {
                Success = true, PreparedPath = copy, OriginalSha256 = current.Sha256,
                PatchedSha256 = patched.Sha256, Verification = record,
                Plan = BuildPlan(current, patched, copy, record),
                Message = "已准备好：将用已验证的 4GB 主程序替换当前主程序（原文件会备份，可撤销）。"
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Fail("LAA_COPY_FAILED", $"无法生成副本：{ex.Message}");
        }
        finally
        {
            if (!prepared && File.Exists(copy))
                try { File.Delete(copy); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    private static bool SetLaaBit(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        using var reader = new BinaryReader(stream);
        stream.Position = 60;
        var peOffset = reader.ReadInt32();
        if (peOffset < 64 || peOffset > stream.Length - 24) return false;
        stream.Position = peOffset;
        if (reader.ReadUInt32() != 0x00004550) return false; // "PE\0\0"
        stream.Position = peOffset + 22L;
        var lowByte = reader.ReadByte();
        stream.Position--;
        stream.WriteByte((byte)(lowByte | PeInspector.LargeAddressAware));
        stream.Flush(flushToDisk: true);
        return true;
    }

    public LaaInspection Inspect()
    {
        var current = PeInspector.Inspect(ExePath);
        var verified = FindVerifiedOriginal(current);
        return new LaaInspection
        {
            Current = current,
            VerifiedOriginal = verified,
            SteamUnencryptedSourceUrl = SteamUnencryptedRecord?.SourceUrl,
            GuidanceCode = current.Status == "unknown" ? "LAA_UNKNOWN" :
                current.LargeAddressAware == true ? "LAA_ALREADY_ENABLED" :
                verified is { SteamVerified: true } ? "LAA_READY_FOR_VERIFIED_BUILD" : "LAA_GUIDANCE_ONLY",
            Guidance = current.LargeAddressAware == true
                ? "已开启 LAA。这不等于该版本已经通过 Steam 实机启动验证；无需自动写入。"
                : verified is { SteamVerified: true }
                    ? "此发行版/构建有实机启动证据；仍须玩家确认工具和替换预览。"
                    : "此构建没有 Steam 实机启动证据。可生成待实测副本；替换游戏 EXE 需通过实机验证。"
        };
    }

    public LaaPreparationResult PrepareBuiltInCopy()
    {
        if (_gameProbe.IsGameRunning()) return Fail("GAME_RUNNING", "请先退出游戏，再生成 4GB 副本。");
        var current = PeInspector.Inspect(ExePath);
        if (current.LargeAddressAware == true)
            return new LaaPreparationResult { Success = true, AlreadyEnabled = true, Message = "当前 EXE 已开启 LAA。" };
        if (current.LargeAddressAware != false || current.Sha256 is null)
            return Fail("LAA_UNKNOWN", "当前 EXE 的 LAA 状态无法识别。");

        var copy = Path.Combine(_profile.DataRoot, "laa-staging", Guid.NewGuid().ToString("N"), "DAOrigins.exe");
        var prepared = false;
        try
        {
            FileSystemUtil.CopyFileDurable(ExePath, copy, overwrite: false);
            if (!string.Equals(Hashing.Sha256File(copy), current.Sha256, StringComparison.OrdinalIgnoreCase))
                return Fail("LAA_EXTERNAL_CHANGE", "主程序在复制期间已改变，请重新检测。");
            using (var stream = new FileStream(copy, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            using (var reader = new BinaryReader(stream))
            {
                stream.Position = 60;
                var peOffset = reader.ReadInt32();
                if (peOffset < 64 || peOffset > stream.Length - 24)
                    return Fail("LAA_UNKNOWN", "PE 头偏移无效。");
                stream.Position = peOffset + 22L;
                var lowByte = reader.ReadByte();
                stream.Position--;
                stream.WriteByte((byte)(lowByte | PeInspector.LargeAddressAware));
                stream.Flush(flushToDisk: true);
            }
            var diff = LaaPeVerifier.ValidateOnlyLaaBit(ExePath, copy);
            if (!diff.Valid || !string.Equals(Hashing.Sha256File(ExePath), current.Sha256, StringComparison.OrdinalIgnoreCase))
                return Fail("LAA_UNEXPECTED_BYTES", "无法确认主程序未改变或副本仅设置了 LAA 位。");
            var patched = PeInspector.Inspect(copy);
            if (patched.LargeAddressAware != true || patched.Sha256 is null)
                return Fail("LAA_NOT_APPLIED", "副本未通过 LAA 核对。");
            var verified = FindVerifiedOriginal(current);
            if (verified is not null && !verified.MatchesPatchedFile(patched))
                return Fail("LAA_PATCH_HASH_MISMATCH", "副本与实机验证记录的哈希不一致。");
            prepared = true;
            return new LaaPreparationResult
            {
                Success = true, PreparedPath = copy, OriginalSha256 = current.Sha256,
                PatchedSha256 = patched.Sha256, Verification = verified,
                Plan = verified is null ? null : BuildPlan(current, patched, copy, verified),
                Message = verified is null
                    ? "已生成仅修改 LAA 位的待实测副本。当前构建缺少 Steam 启动证据，游戏文件保持原样。"
                    : "副本通过验证。检查独立替换预览后即可应用。"
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Fail("LAA_COPY_FAILED", $"无法生成副本：{ex.Message}");
        }
        finally
        {
            if (!prepared && File.Exists(copy))
                try { File.Delete(copy); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    /// <summary>
    /// Path A: patch a private copy with a player-selected, hash-confirmed tool. The game EXE
    /// is never passed to the tool. A plan is produced only after exact byte-change checks.
    /// </summary>
    public LaaPreparationResult PrepareWithTool(LaaToolPatchRequest request)
    {
        if (_gameProbe.IsGameRunning())
            return Fail("GAME_RUNNING", "游戏正在运行；退出后再复制/修补 EXE。");
        var current = PeInspector.Inspect(ExePath);
        var result = new LaaPreparationResult
        {
            OriginalSha256 = current.Sha256,
            Verification = FindVerifiedOriginal(current)
        };
        if (current.Status == "unknown" || current.Sha256 is null)
            return Fail("LAA_UNKNOWN", "无法识别当前 DAOrigins.exe，拒绝自动修改。", result);
        if (current.LargeAddressAware == true)
        {
            result.Success = true;
            result.AlreadyEnabled = true;
            result.Message = "当前 EXE 已开启 LAA；没有写入。";
            return result;
        }
        if (current.LargeAddressAware != false)
            return Fail("LAA_UNKNOWN", "当前 EXE 的 LAA 状态未知，拒绝自动修改。", result);
        if (result.Verification is null || !result.Verification.SteamVerified)
            return Guidance("LAA_GUIDANCE_ONLY",
                "当前构建没有 F（同版真实 Steam 启动）证据；自动写入关闭，仅提供指引。", result);
        if (!request.UserConfirmed)
            return Fail("LAA_CONSENT_REQUIRED", "玩家未确认使用该工具与替换主程序。", result);
        if (string.IsNullOrWhiteSpace(request.ToolPath) || !File.Exists(request.ToolPath))
            return Fail("LAA_TOOL_MISSING", "未找到玩家选择的 4GB 工具。", result);
        if (!Hashing.IsHexSha256(request.ConfirmedToolSha256) ||
            !string.Equals(Hashing.Sha256File(request.ToolPath), request.ConfirmedToolSha256,
                StringComparison.OrdinalIgnoreCase))
            return Fail("LAA_TOOL_UNTRUSTED", "工具哈希与玩家确认的版本不一致，拒绝执行。", result);
        result.ToolSha256 = Hashing.Sha256File(request.ToolPath);

        var stageDir = Path.Combine(_profile.DataRoot, "laa-staging", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stageDir);
        var copy = Path.Combine(stageDir, "DAOrigins.exe");
        try
        {
            FileSystemUtil.CopyFileDurable(ExePath, copy, overwrite: false);
            if (!string.Equals(Hashing.Sha256File(copy), current.Sha256, StringComparison.OrdinalIgnoreCase))
                return Fail("LAA_COPY_FAILED", "暂存副本哈希与当前 EXE 不一致。", result);
            result.Log.Add("已复制当前 EXE 到私有暂存目录；原 EXE 未传给工具。");
            var run = _runner.Run(request.ToolPath, copy, request.Timeout);
            result.Log.Add($"工具返回码 {run.ExitCode}。");
            if (run.ExitCode != 0)
                return Fail("LAA_TOOL_FAILED", $"工具返回非零（{run.ExitCode}）；未进入替换预览。", result);

            var afterCurrent = PeInspector.Inspect(ExePath);
            if (!string.Equals(afterCurrent.Sha256, current.Sha256, StringComparison.OrdinalIgnoreCase))
                return Fail("LAA_EXTERNAL_CHANGE", "工具运行期间当前游戏 EXE 被外部改变；拒绝继续。", result);
            var patched = PeInspector.Inspect(copy);
            if (patched.LargeAddressAware != true)
                return Fail("LAA_NOT_APPLIED", "工具返回 0，但副本的 LAA 位仍为未开启；拒绝继续。", result);
            if (!string.Equals(patched.FileVersion, current.FileVersion, StringComparison.OrdinalIgnoreCase) ||
                patched.PeTimestamp != current.PeTimestamp || patched.Length != current.Length)
                return Fail("LAA_BUILD_CHANGED", "修补后构建/版本/大小发生变化，超出允许范围。", result);
            var diff = LaaPeVerifier.ValidateOnlyLaaBit(ExePath, copy);
            if (!diff.Valid)
                return Fail("LAA_UNEXPECTED_BYTES", diff.Message, result);
            if (!string.Equals(patched.Sha256, result.Verification.PatchedSha256,
                    StringComparison.OrdinalIgnoreCase))
                return Fail("LAA_PATCH_HASH_MISMATCH",
                    "修补副本哈希与已验证候选不一致；不能用工具返回码替代校验。", result);
            result.PreparedPath = copy;
            result.PatchedSha256 = patched.Sha256;
            result.Plan = BuildPlan(current, patched, copy, result.Verification);
            result.Success = true;
            result.Message = "修补副本通过字节级校验；只生成了替换预览，尚未写游戏目录。";
            result.Log.Add("字节差异仅限 COFF Characteristics 的 LAA 位；构建号、版本和长度未变。");
            return result;
        }
        catch (Exception ex)
        {
            try { if (Directory.Exists(stageDir)) Directory.Delete(stageDir, true); } catch { }
            return Fail("LAA_TOOL_FAILED", $"修补失败：{ex.Message}", result);
        }
    }

    /// <summary>
    /// Path B: bind a player-provided replacement EXE by exact verified hashes/build. The
    /// candidate is never executed.
    /// </summary>
    public LaaPreparationResult PrepareReplacement(string candidatePath)
    {
        var current = PeInspector.Inspect(ExePath);
        var result = new LaaPreparationResult { OriginalSha256 = current.Sha256 };
        if (current.LargeAddressAware == true)
        {
            result.Success = true;
            result.AlreadyEnabled = true;
            result.Message = "当前 EXE 已开启 LAA；没有写入。";
            return result;
        }
        if (current.LargeAddressAware != false || current.Sha256 is null)
            return Fail("LAA_UNKNOWN", "当前 EXE 的 LAA 状态未知，拒绝替换。", result);
        if (!File.Exists(candidatePath))
            return Fail("LAA_CANDIDATE_MISSING", "未找到玩家提供的替换 EXE。", result);
        var candidate = PeInspector.Inspect(candidatePath);
        if (candidate.LargeAddressAware != true || candidate.Sha256 is null ||
            candidate.Status == "unknown")
            return Fail("LAA_CANDIDATE_INVALID", "候选 EXE 不是可验证的已开启 LAA 构建。", result);
        if (!string.Equals(candidate.FileVersion, current.FileVersion, StringComparison.OrdinalIgnoreCase) ||
            candidate.PeTimestamp != current.PeTimestamp || candidate.Length != current.Length)
            return Fail("LAA_BUILD_MISMATCH", "候选 EXE 的构建/版本/大小与当前游戏不一致。", result);
        var verification = _catalog.Builds.FirstOrDefault(v =>
            v.SteamVerified &&
            string.Equals(v.OriginalSha256, current.Sha256, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(v.PatchedSha256, candidate.Sha256, StringComparison.OrdinalIgnoreCase) &&
            v.MatchesOriginal(current) && v.MatchesPatchedFile(candidate));
        if (verification is null)
            return Guidance("LAA_CANDIDATE_UNVERIFIED",
                "候选哈希/构建没有与当前游戏匹配的实机启动证据；不执行替换。", result);
        var diff = LaaPeVerifier.ValidateOnlyLaaBit(ExePath, candidatePath);
        if (!diff.Valid)
            return Fail("LAA_UNEXPECTED_BYTES", diff.Message, result);
        result.Verification = verification;
        result.PreparedPath = Path.GetFullPath(candidatePath);
        result.PatchedSha256 = candidate.Sha256;
        result.Plan = BuildPlan(current, candidate, result.PreparedPath, verification);
        result.Success = true;
        result.Message = "候选 EXE 通过哈希/构建/字节差异校验；未执行候选，只生成替换预览。";
        return result;
    }

    private LaaBuildVerification? FindVerifiedOriginal(LafStatus current) =>
        _catalog.Builds.FirstOrDefault(v => v.SteamVerified && v.MatchesOriginal(current));

    private DeploymentPlan BuildPlan(LafStatus current, LafStatus patched, string sourcePath,
        LaaBuildVerification verification)
    {
        var plan = new DeploymentPlan
        {
            Kind = RecipeId,
            ProfileId = _profile.ProfileId,
            Title = "4GB/LAA 高级选项（独立事务）",
            SelectedComponents = [RecipeId],
            LanguageMode = LanguageModeIds.KeepExisting,
            SourceHashes = [patched.Sha256 ?? ""],
            LaaVerification = new LaaBuildVerification
            {
                Id = verification.Id,
                Release = verification.Release,
                Build = verification.Build,
                FileVersion = verification.FileVersion,
                PeTimestamp = verification.PeTimestamp,
                Length = verification.Length,
                OriginalSha256 = verification.OriginalSha256,
                PatchedSha256 = verification.PatchedSha256,
                SteamVerified = true,
                Evidence = verification.Evidence,
                SourceUrl = verification.SourceUrl,
                VerifiedUtc = verification.VerifiedUtc
            },
            Notes =
            [
                $"已验证构建：{verification.Release} / {verification.Build}",
                $"原 SHA-256：{current.Sha256}",
                $"替换 SHA-256：{patched.Sha256}",
                "普通模组/分享清单不能触发此事务。替换前会再次核对源和目标。",
                "该项只改变允许的 PE LAA 位，不等于已通过 Steam 实机启动验证。"
            ]
        };
        plan.FileOps.Add(new FileOperation
        {
            OperationId = "laa-" + Hashing.Sha256Text(patched.Sha256 ?? "")[..12],
            Root = RootKind.Game,
            RelativePath = ExeRelativePath,
            Action = FileAction.Replace,
            BeforeSha256 = current.Sha256,
            AfterSha256 = patched.Sha256,
            SourceId = "laa-verified-build",
            SourcePath = sourcePath,
            SourceMember = null,
            ComponentId = RecipeId,
            Length = patched.Length,
            Protected = false,
            Note = "已按构建/哈希/字节差异验证；由玩家单独确认的高级事务替换。"
        });
        var targetVolume = FileSystemUtil.CanonicalVolume(_profile.GameRoot);
        var dataVolume = FileSystemUtil.CanonicalVolume(_profile.DataRoot);
        plan.BytesRequiredByVolume[targetVolume] = patched.Length;
        plan.BytesRequiredByVolume[dataVolume] =
            plan.BytesRequiredByVolume.GetValueOrDefault(dataVolume) + patched.Length * 2;
        PlanFingerprint.Apply(plan, _profile);
        return plan;
    }

    private static LaaPreparationResult Fail(string code, string message, LaaPreparationResult? result = null)
    {
        result ??= new LaaPreparationResult();
        result.Success = false;
        result.ErrorCode = code;
        result.Message = message;
        return result;
    }

    private static LaaPreparationResult Guidance(string code, string message,
        LaaPreparationResult result)
    {
        result.GuidanceOnly = true;
        return Fail(code, message, result);
    }
}

public sealed class LaaByteDiffResult
{
    public bool Valid { get; set; }
    public string Message { get; set; } = "";
    public List<long> AllowedOffsets { get; } = new();
}

public static class LaaPeVerifier
{
    public static LaaByteDiffResult ValidateOnlyLaaBit(string originalPath, string patchedPath)
    {
        var result = new LaaByteDiffResult();
        if (!File.Exists(originalPath) || !File.Exists(patchedPath))
            return Invalid("原始或候选 EXE 不存在。");
        var original = File.ReadAllBytes(originalPath);
        var patched = File.ReadAllBytes(patchedPath);
        if (original.Length != patched.Length)
            return Invalid("候选与当前 EXE 长度不同。");
        if (original.Length < 64 || original[0] != 'M' || original[1] != 'Z')
            return Invalid("原始 EXE 不是 MZ 文件。");
        var pe = BitConverter.ToInt32(original, 60);
        if (pe < 0 || pe + 24 > original.Length ||
            original[pe] != 'P' || original[pe + 1] != 'E' ||
            patched[pe] != 'P' || patched[pe + 1] != 'E')
            return Invalid("PE 头签名无效。");
        var originalChars = BitConverter.ToUInt16(original, pe + 22);
        var patchedChars = BitConverter.ToUInt16(patched, pe + 22);
        if ((originalChars & 0x20) != 0)
            return Invalid("原始 EXE 已开启 LAA，不能作为未开启基线。");
        if (patchedChars != (ushort)(originalChars | 0x20))
            return Invalid("候选没有只设置 LAA 位，COFF Characteristics 变化超出预期。");
        var allowed = new HashSet<long> { pe + 22, pe + 23 };
        for (var i = 0; i < original.Length; i++)
        {
            if (original[i] == patched[i]) continue;
            if (!allowed.Contains(i))
                return Invalid($"候选存在允许范围外的字节变化，偏移 0x{i:X}。");
            result.AllowedOffsets.Add(i);
        }
        if (result.AllowedOffsets.Count == 0)
            return Invalid("候选与原始 EXE 字节相同，LAA 位未改变。");
        result.Valid = true;
        result.Message = "仅 COFF Characteristics 的 LAA 位发生变化。";
        return result;
    }

    private static LaaByteDiffResult Invalid(string message) => new() { Valid = false, Message = message };
}
