using System.Text;
using DaoModManager.Core.Advanced;
using DaoModManager.Core.Archives;
using DaoModManager.Core.Models;
using DaoModManager.Core.Planning;
using DaoModManager.Core.Security;
using DaoModManager.Core.Util;

namespace DaoModManager.Core.Transactions;

public sealed class TransactionService
{
    private readonly string _dataRoot;
    private readonly string? _archiveToolPath;
    private readonly TransactionStore _store;
    private readonly IGameProcessProbe _gameProbe;
    private readonly IDiskSpaceProbe _diskProbe;
    private static readonly object ProcessGate = new();

    public TransactionService(string dataRoot, string? archiveToolPath = null,
        IGameProcessProbe? gameProbe = null, IDiskSpaceProbe? diskProbe = null)
    {
        _dataRoot = dataRoot;
        _archiveToolPath = archiveToolPath;
        _store = new TransactionStore(dataRoot);
        _gameProbe = gameProbe ?? new WindowsGameProcessProbe();
        _diskProbe = diskProbe ?? new WindowsDiskSpaceProbe();
        AppPaths.EnsureDataDirectories(dataRoot);
    }

    public TransactionRecord? Find(string transactionId) => _store.Load(transactionId);

    public List<TransactionRecord> List(AppProfile? profile = null)
    {
        var all = _store.LoadAll();
        if (profile is null) return all;
        return all.Where(t => ProfileScope.Matches(profile, t.ProfileKey, t.GameRoot, t.UserRoot)).ToList();
    }

    private enum InternalPlanTrust
    {
        None,
        VerifiedUndo,
        VerifiedLaa
    }

    /// <summary>
    /// Public/generic entry point. It deliberately rejects Undo and 4GB plans; those may
    /// only be executed through <see cref="Undo"/> or <see cref="ApplyLaa"/> after their
    /// respective local-origin/catalog checks. A CLI caller cannot self-label an external
    /// plan as undo/LAA to relax path rules.
    /// </summary>
    public ApplyResult Apply(DeploymentPlan plan, AppProfile profile, ApplyOptions? options = null) =>
        ApplyInternal(plan, profile, options, InternalPlanTrust.None, null);

    /// <summary>
    /// UI-only 4GB entry. Still validated by LaaTransactionGuard at preflight and immediately
    /// before the atomic replace.
    /// </summary>
    public ApplyResult ApplyLaa(DeploymentPlan plan, AppProfile profile, ApplyOptions? options = null) =>
        ApplyInternal(plan, profile, options, InternalPlanTrust.VerifiedLaa, null);

    private ApplyResult ApplyInternal(DeploymentPlan plan, AppProfile profile, ApplyOptions? options,
        InternalPlanTrust trust, TransactionRecord? undoSource)
    {
        options ??= new ApplyOptions();
        var diagnostics = new DiagnosticRecorder(profile);
        TransactionRecord? tx = null;
        lock (ProcessGate)
        {
            WriteLock? writeLock = null;
            try
            {
                writeLock = WriteLock.Acquire(_dataRoot);
                if (!plan.IsIntegrityCheckOnly)
                {
                    var game = WaitForGame(options);
                    if (game is not null) return game;
                }

                var unresolved = _store.LoadAll().Any(t =>
                    ProfileScope.Matches(profile, t.ProfileKey, t.GameRoot, t.UserRoot) &&
                    (t.Phase == TransactionPhase.RecoveryRequired ||
                     (!t.CommitMarker && t.Phase != TransactionPhase.RolledBack)));
                if (unresolved)
                    return Fail("RECOVERY_REQUIRED",
                        "当前安装环境还有未完成或需要人工处理的事务；请先在“历史与设置”中恢复，再应用新计划。");
                // A verified undo can restore ownership even when the original plan only adopted identical files.
                if (trust != InternalPlanTrust.VerifiedUndo &&
                    plan.FileOps.Count == 0 && plan.XmlFiles.All(x => !x.Changed))
                    return Fail("NO_CHANGES", "计划没有文件或 AddIn 变更；未创建事务。");

                if (plan.Blockers.Count > 0 || plan.Conflicts.Any(c => c.Blocking && string.IsNullOrEmpty(c.ChosenSha256)))
                {
                    return new ApplyResult
                    {
                        Success = false,
                        ErrorCode = "PLAN_BLOCKED",
                        Message = "安装计划仍有阻塞项或未解决冲突，拒绝写入。",
                        AffectedFiles = plan.Blockers.Select(b => b.RelativePath ?? "").Where(x => x.Length > 0).ToList()
                    };
                }
                var fingerprint = PlanFingerprint.Compute(plan, profile);
                if (!string.IsNullOrEmpty(plan.PlanFingerprint) &&
                    !string.Equals(fingerprint, plan.PlanFingerprint, StringComparison.OrdinalIgnoreCase))
                {
                    return Fail("PLAN_STALE", "计划指纹与当前输入不一致，请重新预览。");
                }
                plan.PlanFingerprint = fingerprint;

                var preflight = Preflight(plan, profile, options.Progress, trust, undoSource);
                if (preflight is not null) return preflight;
                if (plan.IsIntegrityCheckOnly)
                    return new ApplyResult { Success = true, Message = "完整性校对通过。所选文件和注册已一致，无需安装。" };

                var txId = Guid.NewGuid().ToString("N");
                var profileKey = ProfileScope.ComputeKey(profile);
                var ownership = new OwnershipStore(_dataRoot, profileKey);
                var ownershipTargets = plan.FileOps.Select(o => (o.Root, o.RelativePath))
                    .Concat(plan.XmlFiles.Where(x => x.Changed)
                        .Select(x => (RootKind.User, x.RelativePath)))
                    .ToList();
                tx = new TransactionRecord
                {
                    TransactionId = txId,
                    ProfileKey = profileKey,
                    PlanId = plan.PlanId,
                    PlanFingerprint = plan.PlanFingerprint,
                    Plan = plan,
                    Phase = TransactionPhase.Preparing,
                    GameRoot = profile.GameRoot,
                    UserRoot = profile.UserRoot,
                    UndoOfTransactionId = options.UndoOfTransactionId,
                    OwnershipBefore = ownership.Capture(profileKey, ownershipTargets)
                };
                _store.Save(tx);
                diagnostics.Add("TX_CREATED", $"创建事务，共 {plan.FileOps.Count} 个文件操作。", "preparing",
                    transactionId: txId);

                StageFiles(plan, profile, tx, options.Progress, diagnostics, options.CancellationToken);
                options.CancellationToken.ThrowIfCancellationRequested();
                tx.Phase = TransactionPhase.Staged;
                _store.Save(tx);
                CrashInjector.Hit("after_stage");

                CreateBackups(plan, profile, tx, diagnostics, options.CancellationToken);
                options.CancellationToken.ThrowIfCancellationRequested();
                tx.Phase = TransactionPhase.BackedUp;
                _store.Save(tx);
                diagnostics.Add("BACKUP_COMPLETE", "所有被覆盖文件已备份并复核。", "backup",
                    transactionId: txId);
                CrashInjector.Hit("after_backup");

                tx.Phase = TransactionPhase.Applying;
                _store.Save(tx);
                var firstChange = true;
                foreach (var op in plan.FileOps)
                {
                    options.CancellationToken.ThrowIfCancellationRequested();
                    options.Progress?.Report(new ProgressEvent
                    {
                        Stage = "apply",
                        Message = $"应用 {op.RelativePath}",
                        Percent = 0
                    });
                    var intent = new TransactionOperationLog
                    {
                        OperationId = op.OperationId,
                        Stage = "intent",
                        Result = "pending",
                        ExpectedSha256 = op.AfterSha256,
                        ActualSha256 = CurrentSha(profile, op).Sha
                    };
                    _store.AppendOperation(tx.TransactionId, intent);

                    if (op.Action != FileAction.NoOp && firstChange)
                    {
                        CrashInjector.Hit("before_first_replace");
                        firstChange = false;
                    }
                    ApplyFileOperation(plan, profile, tx, op, diagnostics);
                    var cr = CurrentSha(profile, op);
                    tx.AppliedHashes[op.OperationId] = cr.Sha;
                    _store.AppendOperation(tx.TransactionId, new TransactionOperationLog
                    {
                        OperationId = op.OperationId,
                        Stage = "applied",
                        Result = "ok",
                        ActualSha256 = cr.Sha,
                        Message = op.Action.ToString()
                    });
                    if (op.Action != FileAction.NoOp)
                        CrashInjector.Hit("after_first_replace");
                }

                options.CancellationToken.ThrowIfCancellationRequested();
                tx.Phase = TransactionPhase.XmlApplying;
                _store.Save(tx);
                CrashInjector.Hit("before_xml");
                ApplyXmlOperations(plan, profile, tx, diagnostics);
                _store.Save(tx);
                CrashInjector.Hit("after_xml");

                tx.Phase = TransactionPhase.Verifying;
                _store.Save(tx);
                VerifyFinalState(plan, profile);
                CrashInjector.Hit("before_commit");
                tx.CommitMarker = true;
                tx.Phase = TransactionPhase.Committed;
                _store.Save(tx);
                CrashInjector.Hit("after_commit");

                FinalizeMetadata(tx, diagnostics);
                TryDeleteStaging(tx);
                diagnostics.Add("TX_COMMITTED", "事务已提交并通过终态校验。", "commit",
                    transactionId: txId);
                WriteDiagnostics(tx, diagnostics);
                return new ApplyResult
                {
                    Success = true,
                    TransactionId = txId,
                    Message = string.Equals(plan.Kind, "undo", StringComparison.OrdinalIgnoreCase)
                        ? "撤销完成；撤销前状态也已备份。"
                        : "安装完成。所有覆盖均已备份，可从此事务撤销。"
                };
            }
            catch (WriteLockException ex)
            {
                return Fail(ex.Code, ex.Message);
            }
            catch (Exception ex)
            {
                var code = MapError(ex);
                if (tx is not null && !tx.CommitMarker)
                {
                    tx.ErrorCode = code;
                    tx.ErrorMessage = ex.Message;
                    _store.Save(tx);
                    diagnostics.Add(code, ex.Message, "failure", transactionId: tx.TransactionId, severity: "error");
                    var rb = Rollback(tx, diagnostics, ex.Message);
                    WriteDiagnostics(tx, diagnostics);
                    return new ApplyResult
                    {
                        Success = false,
                        TransactionId = tx.TransactionId,
                        ErrorCode = rb.RecoveryRequired ? "RECOVERY_REQUIRED" : code,
                        Message = rb.RecoveryRequired
                            ? "操作失败，自动回滚遇到外部改动，已保留恢复状态。"
                            : "操作失败，已自动回滚到安装前状态。",
                        RecoveryRequired = rb.RecoveryRequired,
                        AffectedFiles = rb.ExternalFiles.ToList()
                    };
                }
                if (tx is not null && tx.CommitMarker)
                {
                    try
                    {
                        FinalizeMetadata(tx, diagnostics);
                        WriteDiagnostics(tx, diagnostics);
                        return new ApplyResult
                        {
                            Success = true, TransactionId = tx.TransactionId,
                            Message = "已提交；元数据补写完成。"
                        };
                    }
                    catch (Exception metaEx)
                    {
                        return new ApplyResult
                        {
                            Success = false,
                            TransactionId = tx.TransactionId,
                            ErrorCode = "RECOVERY_REQUIRED",
                            Message = $"已写入目标但元数据未完成，请在重启后恢复：{metaEx.Message}",
                            RecoveryRequired = true
                        };
                    }
                }
                return Fail(code, ex.Message);
            }
            finally
            {
                try { writeLock?.Dispose(); } catch { }
            }
        }
    }

    private ApplyResult? WaitForGame(ApplyOptions options)
    {
        if (!_gameProbe.IsGameRunning()) return null;
        if (!options.WaitForGameExit)
            return Fail("GAME_RUNNING", "游戏正在运行；已推迟写入。请关闭游戏后重试。");
        var deadline = DateTime.UtcNow + options.WaitTimeout;
        while (DateTime.UtcNow < deadline)
        {
            if(options.CancellationToken.WaitHandle.WaitOne(500))
                return Fail("CANCELLED","等待游戏退出时已取消，未写入文件。");
            if (!_gameProbe.IsGameRunning()) return null;
        }
        return Fail("GAME_RUNNING", "等待游戏退出超时；未写入任何文件。");
    }

    private ApplyResult? Preflight(DeploymentPlan plan, AppProfile profile,
        IProgress<ProgressEvent>? progress, InternalPlanTrust trust, TransactionRecord? undoSource)
    {
        var undoPlanKind = string.Equals(plan.Kind, "undo", StringComparison.OrdinalIgnoreCase);
        if(!undoPlanKind && plan.FileOps.Any(op=>DaoModManager.Core.Planning.AwakeningSupport.Recognized(op.RelativePath,op.AfterSha256)))
        {
            var recipes = DaoModManager.Core.Planning.AwakeningSupport.Prepare(profile,new DeploymentPlan());
            if(recipes.Count!=4) return Fail("PLAN_STALE","《觉醒》原始资源已变化，请重新预览。");
        }
        var laaPlanKind = string.Equals(plan.Kind, "laa-4gb", StringComparison.OrdinalIgnoreCase);
        if (undoPlanKind && (trust != InternalPlanTrust.VerifiedUndo || undoSource is null))
            return Fail("PLAN_ORIGIN_UNTRUSTED",
                "外部计划不能被标记为撤销；撤销只能由管理器从已验证的本机事务生成。");
        if (laaPlanKind && trust != InternalPlanTrust.VerifiedLaa)
            return Fail("PLAN_ORIGIN_UNTRUSTED",
                "外部计划不能触发 4GB/LAA 事务；请使用高级选项内的专用入口。");
        if (undoPlanKind)
        {
            var inverseCheck = ValidateUndoPlan(plan, undoSource!, profile);
            if (inverseCheck is not null) return inverseCheck;
        }
        if (laaPlanKind)
        {
            var guard = LaaTransactionGuard.Validate(plan, profile);
            if (!guard.Valid) return Fail(guard.Code, guard.Message);
        }
        foreach (var op in plan.FileOps)
        {
            var target = ResolveTarget(profile, op.Root, op.RelativePath);
            if (!plan.Kind.Equals("undo", StringComparison.OrdinalIgnoreCase) &&
                op.Root == RootKind.User && !Sources.UserTargetPolicy.IsAllowedOrdinary(op.RelativePath, out _))
                return Fail("PATH_UNSAFE", $"计划目标越出普通 USER 白名单：{op.RelativePath}");
            if (op.Root == RootKind.Game && !plan.Kind.Equals("undo", StringComparison.OrdinalIgnoreCase))
            {
                var isDafix = string.Equals(op.ComponentId, "dafix", StringComparison.OrdinalIgnoreCase) &&
                              new[] { "DAFix.asi", "DAFix.ini", "dinput8.dll" }
                                  .Contains(Path.GetFileName(op.RelativePath), StringComparer.OrdinalIgnoreCase) &&
                              op.RelativePath.StartsWith("bin_ship/", StringComparison.OrdinalIgnoreCase);
                var isLaa = string.Equals(plan.Kind, "laa-4gb", StringComparison.OrdinalIgnoreCase) &&
                            op.ComponentId == "laa-4gb" &&
                            op.RelativePath.Equals("bin_ship/DAOrigins.exe",
                                StringComparison.OrdinalIgnoreCase);
                if (!isDafix && !isLaa)
                    return Fail("PATH_UNSAFE", $"普通计划不得写 GAME：{op.RelativePath}");
            }
            var actual = CurrentTarget(target);
            switch (op.Action)
            {
                case FileAction.Add when actual.Exists:
                    return Fail("PLAN_STALE", $"预览后目标已被其他程序创建：{op.RelativePath}");
                case FileAction.Replace or FileAction.Remove when !actual.Exists:
                    return Fail("PLAN_STALE", $"预览后目标已消失：{op.RelativePath}");
                case FileAction.Replace or FileAction.Remove when
                    !string.Equals(actual.Sha, op.BeforeSha256, StringComparison.OrdinalIgnoreCase):
                    return Fail("PLAN_STALE", $"预览后目标内容已改变：{op.RelativePath}");
                case FileAction.NoOp when !actual.Exists ||
                                           !string.Equals(actual.Sha, op.AfterSha256, StringComparison.OrdinalIgnoreCase):
                    return Fail("PLAN_STALE", $"相同副本在预览后发生变化：{op.RelativePath}");
            }
            if (op.Action is FileAction.Add or FileAction.Replace)
            {
                if (string.IsNullOrWhiteSpace(op.SourcePath))
                    return Fail("PLAN_STALE", $"缺少源文件引用：{op.RelativePath}");
                if (string.IsNullOrEmpty(op.SourceMember))
                {
                    if (!File.Exists(op.SourcePath))
                        return Fail("PLAN_STALE", $"源文件不存在：{op.RelativePath}");
                    if (!string.Equals(Hashing.Sha256File(op.SourcePath), op.AfterSha256,
                            StringComparison.OrdinalIgnoreCase))
                        return Fail("PLAN_STALE", $"源文件哈希已改变：{op.RelativePath}");
                }
                else if (!File.Exists(op.SourcePath) && !Directory.Exists(op.SourcePath))
                    return Fail("PLAN_STALE", $"源归档不存在：{op.RelativePath}");
            }
            if (op.Action != FileAction.NoOp && op.Protected && !plan.RequiresProtectedOverride &&
                !plan.Kind.Equals("undo", StringComparison.OrdinalIgnoreCase))
                return Fail("PROTECTED_RESOURCE", $"受保护资源不得由普通安装覆盖：{op.RelativePath}");
        }
        foreach (var xml in plan.XmlFiles.Where(x => x.Changed || plan.IsIntegrityCheckOnly))
        {
            if (!Sources.UserTargetPolicy.IsAllowedXml(xml.RelativePath))
                return Fail("PATH_UNSAFE", $"不允许写入 XML：{xml.RelativePath}");
            var path = Path.Combine(profile.UserRoot, xml.RelativePath.Replace('/', Path.DirectorySeparatorChar));
            SafePath.EnsureNoEscapingReparsePoint(profile.UserRoot, path);
            var actual = CurrentTarget(path);
            if (xml.FileExists)
            {
                if (!actual.Exists || !string.Equals(actual.Sha, xml.BeforeSha256, StringComparison.OrdinalIgnoreCase))
                    return Fail("PLAN_STALE", "AddIns.xml 已在预览后改变。");
            }
            else if (actual.Exists)
            {
                return Fail("PLAN_STALE", "AddIns.xml 在预览后出现，需重新预览。");
            }
            if (xml.Changed && !xml.Delete)
            {
                if (string.IsNullOrWhiteSpace(xml.ProjectedAfterBase64))
                    return Fail("PLAN_STALE", "XML 投影为空。");
                var bytes = Convert.FromBase64String(xml.ProjectedAfterBase64);
                if (!string.Equals(Hashing.Sha256Bytes(bytes), xml.ProjectedAfterSha256,
                        StringComparison.OrdinalIgnoreCase))
                    return Fail("PLAN_STALE", "XML 投影哈希无效。");
                try { AddIns.AddInDocument.Parse(bytes); }
                catch (Exception ex) { return Fail("ADDINS_XML_INVALID", $"XML 投影不合法：{ex.Message}"); }
            }
        }
        foreach (var (volume, bytes) in plan.BytesRequiredByVolume)
        {
            var root = volume.EndsWith('\\') ? volume : volume + "\\";
            var free = _diskProbe.GetAvailableFreeSpace(root);
            if (free > 0 && free < bytes + 16L * 1024 * 1024)
                return Fail("DISK_FULL",
                    $"卷 {volume} 可用空间不足：需要约 {bytes / 1048576} MiB，可用 {free / 1048576} MiB。");
        }
        return null;
    }

    private void StageFiles(DeploymentPlan plan, AppProfile profile, TransactionRecord tx,
        IProgress<ProgressEvent>? progress, DiagnosticRecorder diagnostics, CancellationToken ct)
    {
        var staging = _store.StagingRoot(tx.TransactionId);
        Directory.CreateDirectory(staging);
        var ops = plan.FileOps.Where(o => o.Action is FileAction.Add or FileAction.Replace).ToList();
        var groups = ops.GroupBy(o => o.SourcePath ?? "", StringComparer.OrdinalIgnoreCase);
        long total = ops.Sum(o => o.Length);
        long done = 0;
        foreach (var group in groups)
        {
            ct.ThrowIfCancellationRequested();
            var sourcePath = group.Key;
            var archiveOps = group.Where(o => !string.IsNullOrEmpty(o.SourceMember)).ToList();
            var fileOps = group.Where(o => string.IsNullOrEmpty(o.SourceMember)).ToList();
            foreach (var op in fileOps)
            {
                ct.ThrowIfCancellationRequested();
                var dest = Path.Combine(staging, op.OperationId + ".stage");
                FileSystemUtil.CopyFileDurable(op.SourcePath!, dest, overwrite: false);
                var hash = Hashing.Sha256File(dest);
                if (!string.Equals(hash, op.AfterSha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException($"源文件哈希不符：{op.RelativePath}");
                if (new FileInfo(dest).Length != op.Length)
                    throw new InvalidDataException($"源文件大小不符：{op.RelativePath}");
                done += op.Length;
                progress?.Report(new ProgressEvent
                {
                    Stage = "stage", Message = op.RelativePath, BytesDone = done, BytesTotal = total,
                    Percent = total > 0 ? (int)(done * 100 / total) : 0
                });
            }
            if (archiveOps.Count == 0) continue;
            using var source = ArchiveService.Open(sourcePath, _archiveToolPath);
            if (source.RequiresExtraction)
                source.EnsureExtractedAsync(Path.Combine(_dataRoot, "cache"), progress, ct)
                    .GetAwaiter().GetResult();
            foreach (var op in archiveOps)
            {
                ct.ThrowIfCancellationRequested();
                var dest = Path.Combine(staging, op.OperationId + ".stage");
                ArchiveService.CopyMemberToFileAsync(source, op.SourceMember!, dest, op.Length,
                        op.AfterSha256!, Path.Combine(_dataRoot, "cache"), progress, ct)
                    .GetAwaiter().GetResult();
                done += op.Length;
                diagnostics.Add("STAGED", "已解包并校验。", "stage", op.RelativePath,
                    op.AfterSha256, Hashing.Sha256File(dest), tx.TransactionId);
                progress?.Report(new ProgressEvent
                {
                    Stage = "stage", Message = op.RelativePath, BytesDone = done, BytesTotal = total,
                    Percent = total > 0 ? (int)(done * 100 / total) : 0
                });
            }
        }
        progress?.Report(new ProgressEvent
        {
            Stage = "stage", Message = "暂存与校验完成", BytesDone = total, BytesTotal = total, Percent = 100
        });
    }

    private void CreateBackups(DeploymentPlan plan, AppProfile profile, TransactionRecord tx,
        DiagnosticRecorder diagnostics, CancellationToken ct)
    {
        Directory.CreateDirectory(_store.BackupRoot(tx.TransactionId));
        foreach (var op in plan.FileOps.Where(o => o.Action is FileAction.Replace or FileAction.Remove))
        {
            ct.ThrowIfCancellationRequested();
            var target = ResolveTarget(profile, op.Root, op.RelativePath);
            if (!File.Exists(target))
                throw new IOException($"备份失败，目标不存在：{op.RelativePath}");
            var backupRel = Path.Combine("backups", op.OperationId + ".bak");
            var backup = Path.Combine(_store.DirectoryFor(tx.TransactionId), backupRel);
            try
            {
                FileSystemUtil.CopyFileDurable(target, backup, overwrite: false);
            }
            catch (Exception ex)
            {
                throw new BackupException("BACKUP_FAILED", $"无法备份 {op.RelativePath}：{ex.Message}");
            }
            var actual = Hashing.Sha256File(backup);
            if (!string.Equals(actual, op.BeforeSha256, StringComparison.OrdinalIgnoreCase))
                throw new BackupException("BACKUP_FAILED", $"备份校验失败：{op.RelativePath}");
            tx.Backups.Add(new BackupRecord
            {
                OperationId = op.OperationId,
                Root = op.Root,
                RelativePath = op.RelativePath,
                BackupRelativePath = backupRel.Replace('\\', '/'),
                OriginalSha256 = op.BeforeSha256,
                Existed = true,
                Length = new FileInfo(backup).Length,
                Verified = true
            });
            diagnostics.Add("BACKED_UP", "覆盖前备份已复核。", "backup", op.RelativePath,
                op.BeforeSha256, actual, tx.TransactionId);
        }
        foreach (var xml in plan.XmlFiles.Where(x => x.Changed && x.FileExists))
        {
            ct.ThrowIfCancellationRequested();
            var target = Path.Combine(profile.UserRoot, xml.RelativePath.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(target)) continue;
            var backupRel = Path.Combine("backups", "xml-" + Hashing.Sha256Text(xml.RelativePath)[..12] + ".bak");
            var backup = Path.Combine(_store.DirectoryFor(tx.TransactionId), backupRel);
            FileSystemUtil.CopyFileDurable(target, backup, overwrite: false);
            var actual = Hashing.Sha256File(backup);
            if (!string.Equals(actual, xml.BeforeSha256, StringComparison.OrdinalIgnoreCase))
                throw new BackupException("BACKUP_FAILED", "AddIns.xml 备份校验失败。");
            tx.Backups.Add(new BackupRecord
            {
                OperationId = "xml-" + xml.RelativePath,
                Root = RootKind.User,
                RelativePath = xml.RelativePath,
                BackupRelativePath = backupRel.Replace('\\', '/'),
                OriginalSha256 = xml.BeforeSha256,
                Existed = true,
                Length = new FileInfo(backup).Length,
                Verified = true
            });
            diagnostics.Add("BACKED_UP", "AddIns.xml 覆盖前备份已复核。", "backup", xml.RelativePath,
                xml.BeforeSha256, actual, tx.TransactionId);
        }
    }

    private void ApplyFileOperation(DeploymentPlan plan, AppProfile profile, TransactionRecord tx,
        FileOperation op, DiagnosticRecorder diagnostics)
    {
        var target = ResolveTarget(profile, op.Root, op.RelativePath);
        switch (op.Action)
        {
            case FileAction.NoOp:
            {
                var actual = CurrentTarget(target);
                if (!actual.Exists || !string.Equals(actual.Sha, op.AfterSha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException($"相同副本在应用时变化：{op.RelativePath}");
                return;
            }
            case FileAction.Remove:
            {
                var actual = CurrentTarget(target);
                if (!actual.Exists || !string.Equals(actual.Sha, op.BeforeSha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException($"删除目标状态不符：{op.RelativePath}");
                File.Delete(target);
                if (File.Exists(target)) throw new IOException($"删除失败：{op.RelativePath}");
                diagnostics.Add("FILE_REMOVED", "已删除事务拥有的目标。", "apply", op.RelativePath,
                    op.BeforeSha256, null, tx.TransactionId);
                return;
            }
            case FileAction.Add:
            case FileAction.Replace:
            {
                var staged = Path.Combine(_store.StagingRoot(tx.TransactionId), op.OperationId + ".stage");
                if (!File.Exists(staged)) throw new IOException($"暂存文件缺失：{op.RelativePath}");
                if (string.Equals(plan.Kind, "laa-4gb", StringComparison.OrdinalIgnoreCase))
                {
                    var guard = LaaTransactionGuard.Validate(plan, profile, staged, target);
                    if (!guard.Valid) throw new LaaCommitException(guard.Code, guard.Message);
                }
                EnsureDirectoryWithTracking(Path.GetDirectoryName(target)!, profile, tx);
                var temp = Path.Combine(Path.GetDirectoryName(target)!,
                    "." + Path.GetFileName(target) + "." + Guid.NewGuid().ToString("N") + ".tmp");
                try
                {
                    CopyDurable(staged, temp);
                    var tempHash = Hashing.Sha256File(temp);
                    if (!string.Equals(tempHash, op.AfterSha256, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException($"目标同卷临时文件哈希不符：{op.RelativePath}");
                    var current = CurrentTarget(target);
                    if (op.Action == FileAction.Add)
                    {
                        if (current.Exists) throw new IOException($"新增目标已存在：{op.RelativePath}");
                        File.Move(temp, target);
                    }
                    else
                    {
                        if (!current.Exists ||
                            !string.Equals(current.Sha, op.BeforeSha256, StringComparison.OrdinalIgnoreCase))
                            throw new IOException($"替换目标状态已改变：{op.RelativePath}");
                        try
                        {
                            File.Replace(temp, target, null, ignoreMetadataErrors: true);
                        }
                        catch (Exception ex) when (ex is PlatformNotSupportedException or IOException)
                        {
                            File.Move(temp, target, overwrite: true);
                        }
                    }
                }
                finally
                {
                    if (File.Exists(temp)) { try { File.Delete(temp); } catch { } }
                }
                var actual = Hashing.Sha256File(target);
                if (!string.Equals(actual, op.AfterSha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException($"写入后哈希不符：{op.RelativePath}");
                diagnostics.Add("FILE_WRITTEN", "目标已原子替换并复核。", "apply", op.RelativePath,
                    op.AfterSha256, actual, tx.TransactionId);
                return;
            }
            default:
                throw new InvalidOperationException("未知文件操作。");
        }
    }

    private void ApplyXmlOperations(DeploymentPlan plan, AppProfile profile, TransactionRecord tx,
        DiagnosticRecorder diagnostics)
    {
        foreach (var xml in plan.XmlFiles.Where(x => x.Changed))
        {
            // Cancellation at this boundary is safe: rollback has all file backups and the
            // original XML backup. No operation after the commit marker is cancellable.
            var target = Path.Combine(profile.UserRoot, xml.RelativePath.Replace('/', Path.DirectorySeparatorChar));
            SafePath.EnsureNoEscapingReparsePoint(profile.UserRoot, target);
            var actual = CurrentTarget(target);
            if (xml.FileExists)
            {
                if (!actual.Exists || !string.Equals(actual.Sha, xml.BeforeSha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("AddIns.xml 在事务应用前改变。");
            }
            else if (actual.Exists)
            {
                throw new InvalidDataException("AddIns.xml 在事务应用前出现。");
            }
            EnsureDirectoryWithTracking(Path.GetDirectoryName(target)!, profile, tx);
            if (xml.Delete)
            {
                if (File.Exists(target)) File.Delete(target);
                tx.XmlAfterSha256 = null;
            }
            else
            {
                var bytes = Convert.FromBase64String(xml.ProjectedAfterBase64 ??
                                                     throw new InvalidDataException("XML 投影为空。"));
                if (!string.Equals(Hashing.Sha256Bytes(bytes), xml.ProjectedAfterSha256,
                        StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("XML 投影哈希不符。");
                AddIns.AddInDocument.Parse(bytes);
                FileSystemUtil.AtomicWriteAllBytes(target, bytes);
                tx.XmlAfterSha256 = Hashing.Sha256Bytes(bytes);
            }
            diagnostics.Add("XML_WRITTEN", "AddIns.xml 最后写入并复核。", "xml", xml.RelativePath,
                xml.ProjectedAfterSha256, tx.XmlAfterSha256, tx.TransactionId);
            _store.Save(tx);
        }
    }

    private static void VerifyFinalState(DeploymentPlan plan, AppProfile profile)
    {
        foreach (var op in plan.FileOps)
        {
            var path = ResolveTarget(profile, op.Root, op.RelativePath);
            switch (op.Action)
            {
                case FileAction.Add or FileAction.Replace or FileAction.NoOp:
                    if (!File.Exists(path) || !string.Equals(Hashing.Sha256File(path), op.AfterSha256,
                            StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException($"终态校验失败：{op.RelativePath}");
                    break;
                case FileAction.Remove:
                    if (File.Exists(path)) throw new InvalidDataException($"终态仍存在：{op.RelativePath}");
                    break;
            }
        }
        foreach (var xml in plan.XmlFiles.Where(x => x.Changed))
        {
            var path = Path.Combine(profile.UserRoot, xml.RelativePath.Replace('/', Path.DirectorySeparatorChar));
            if (xml.Delete)
            {
                if (File.Exists(path)) throw new InvalidDataException("AddIns.xml 未按撤销计划删除。");
            }
            else
            {
                if (!File.Exists(path) || !string.Equals(Hashing.Sha256File(path), xml.ProjectedAfterSha256,
                        StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("AddIns.xml 终态校验失败。");
            }
        }
    }

    private void FinalizeMetadata(TransactionRecord tx, DiagnosticRecorder diagnostics)
    {
        if (tx.MetadataFinalized) return;
        var plan = tx.Plan ?? throw new InvalidDataException("事务日志缺少计划。");
        var gameRoot = tx.GameRoot ?? "";
        var userRoot = tx.UserRoot ?? "";
        if (string.IsNullOrWhiteSpace(tx.ProfileKey))
            tx.ProfileKey = ProfileScope.ComputeKey(gameRoot, userRoot);
        var profileKey = tx.ProfileKey;
        var ownership = new OwnershipStore(_dataRoot, profileKey);
        var updates = new List<OwnershipRecord>();
        var existing = ownership.LoadForProfile(profileKey);
        foreach (var op in plan.FileOps)
        {
            if (op.Action == FileAction.NoOp && op.Protected && !plan.RequiresProtectedOverride)
                continue;
            var root = op.Root == RootKind.User ? userRoot : gameRoot;
            var target = Path.Combine(root, op.RelativePath.Replace('/', Path.DirectorySeparatorChar));
            var actual = File.Exists(target) ? Hashing.Sha256File(target) : null;
            var prior = existing.FirstOrDefault(r =>
                OwnershipStore.Key(profileKey, r.Root, r.RelativePath) ==
                OwnershipStore.Key(profileKey, op.Root, op.RelativePath));
            var record = prior ?? new OwnershipRecord
            {
                ProfileKey = profileKey,
                RootPath = root,
                Root = op.Root,
                RelativePath = op.RelativePath,
                BaselineSha256 = op.BeforeSha256,
                Preexisting = op.BeforeSha256 is not null
            };
            record.ProfileKey = profileKey;
            record.RootPath = root;
            record.CurrentSha256 = actual;
            if (op.SupersedesOwnership || op.ComponentId == "language-cleanup")
            {
                record.ComponentIds = new List<string>();
                record.TransactionIds = new List<string>();
            }
            record.ComponentIds = record.ComponentIds
                .Append(op.ComponentId == "language-cleanup" ? "" : op.ComponentId ?? "").Where(x => x.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            record.TransactionIds = record.TransactionIds.Append(tx.TransactionId)
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            record.BackupReference = tx.Backups.FirstOrDefault(b => b.OperationId == op.OperationId)
                ?.BackupRelativePath;
            record.UpdatedUtc = DateTime.UtcNow;
            updates.Add(record);
        }
        if (plan.XmlFiles.Any(x => x.Changed))
        {
            var relative = "Settings/AddIns.xml";
            var prior = existing.FirstOrDefault(r =>
                OwnershipStore.Key(profileKey, r.Root, r.RelativePath) ==
                OwnershipStore.Key(profileKey, RootKind.User, relative));
            var record = prior ?? new OwnershipRecord
            {
                ProfileKey = profileKey,
                RootPath = userRoot,
                Root = RootKind.User,
                RelativePath = relative
            };
            record.ProfileKey = profileKey;
            record.RootPath = userRoot;
            record.XmlKeys = record.XmlKeys.Concat(plan.XmlOps.Select(o =>
                    o.Key.Uid.ToUpperInvariant() + "\u001F" + o.Key.ExtendedModuleUid.ToUpperInvariant()))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            record.ComponentIds = record.ComponentIds.Concat(plan.SelectedComponents)
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            record.TransactionIds = record.TransactionIds.Append(tx.TransactionId)
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            record.CurrentSha256 = tx.XmlAfterSha256;
            record.UpdatedUtc = DateTime.UtcNow;
            updates.Add(record);
        }
        ownership.UpsertAtomic(updates);
        tx.MetadataFinalized = true;
        tx.Log.Add(new TransactionOperationLog
        {
            Stage = "metadata",
            Result = "ownership-written",
            Utc = DateTime.UtcNow
        });
        _store.Save(tx);
        diagnostics.Add("OWNERSHIP_WRITTEN", "拥有权与注册索引已持久化。", "metadata",
            transactionId: tx.TransactionId);
    }

    private RollbackOutcome Rollback(TransactionRecord tx, DiagnosticRecorder diagnostics, string reason)
    {
        tx.Phase = TransactionPhase.RollingBack;
        tx.ErrorMessage = reason;
        _store.Save(tx);
        var plan = tx.Plan;
        if (plan is null) return new RollbackOutcome(false, new[] { "事务缺少计划" });
        var external = new List<string>();
        var gameRoot = tx.GameRoot ?? "";
        var userRoot = tx.UserRoot ?? "";
        foreach (var op in Enumerable.Reverse(plan.FileOps))
        {
            var root = op.Root == RootKind.User ? userRoot : gameRoot;
            var target = Path.Combine(root, op.RelativePath.Replace('/', Path.DirectorySeparatorChar));
            var current = CurrentTarget(target);
            if (op.Action == FileAction.NoOp) continue;
            if (op.BeforeSha256 is null)
            {
                if (!current.Exists) continue;
                if (string.Equals(current.Sha, op.AfterSha256, StringComparison.OrdinalIgnoreCase))
                {
                    try { File.Delete(target); }
                    catch (Exception ex)
                    {
                        external.Add(op.RelativePath);
                        diagnostics.Add("EXTERNAL_CHANGE", $"回滚删除失败：{ex.Message}", "rollback",
                            op.RelativePath, null, current.Sha, tx.TransactionId, "error");
                    }
                }
                else
                {
                    external.Add(op.RelativePath);
                    diagnostics.Add("EXTERNAL_CHANGE", "回滚发现第三方内容，未覆盖。", "rollback",
                        op.RelativePath, op.AfterSha256, current.Sha, tx.TransactionId, "error");
                }
                continue;
            }
            if (current.Exists && string.Equals(current.Sha, op.BeforeSha256, StringComparison.OrdinalIgnoreCase))
                continue;
            if (current.Exists && !string.Equals(current.Sha, op.AfterSha256, StringComparison.OrdinalIgnoreCase))
            {
                external.Add(op.RelativePath);
                diagnostics.Add("EXTERNAL_CHANGE", "回滚发现第三种哈希，保留现场。", "rollback",
                    op.RelativePath, op.AfterSha256, current.Sha, tx.TransactionId, "error");
                continue;
            }
            var backup = tx.Backups.FirstOrDefault(b => b.OperationId == op.OperationId);
            if (backup?.BackupRelativePath is null)
            {
                external.Add(op.RelativePath);
                diagnostics.Add("BACKUP_FAILED", "回滚缺少可用备份。", "rollback", op.RelativePath,
                    op.BeforeSha256, current.Sha, tx.TransactionId, "error");
                continue;
            }
            try
            {
                RestoreFromBackup(tx, backup, target, op.BeforeSha256!);
                diagnostics.Add("ROLLED_BACK", "已还原安装前文件。", "rollback", op.RelativePath,
                    op.BeforeSha256, Hashing.Sha256File(target), tx.TransactionId);
            }
            catch (Exception ex)
            {
                external.Add(op.RelativePath);
                diagnostics.Add("RECOVERY_REQUIRED", $"还原失败：{ex.Message}", "rollback",
                    op.RelativePath, op.BeforeSha256, current.Sha, tx.TransactionId, "error");
            }
        }
        foreach (var xml in plan.XmlFiles.Where(x => x.Changed))
        {
            var target = Path.Combine(userRoot, xml.RelativePath.Replace('/', Path.DirectorySeparatorChar));
            var current = CurrentTarget(target);
            var beforeExists = xml.FileExists;
            if (!beforeExists)
            {
                if (!current.Exists) continue;
                if (current.Sha == xml.ProjectedAfterSha256)
                {
                    try { File.Delete(target); }
                    catch (Exception ex)
                    {
                        external.Add(xml.RelativePath);
                        diagnostics.Add("RECOVERY_REQUIRED", ex.Message, "rollback", xml.RelativePath,
                            null, current.Sha, tx.TransactionId, "error");
                    }
                }
                else
                {
                    external.Add(xml.RelativePath);
                    diagnostics.Add("EXTERNAL_CHANGE", "XML 回滚发现第三方内容。", "rollback",
                        xml.RelativePath, xml.ProjectedAfterSha256, current.Sha, tx.TransactionId, "error");
                }
                continue;
            }
            if (current.Exists && current.Sha == xml.BeforeSha256) continue;
            var after = xml.Delete ? null : xml.ProjectedAfterSha256;
            if (current.Exists && after is not null && current.Sha != after)
            {
                external.Add(xml.RelativePath);
                diagnostics.Add("EXTERNAL_CHANGE", "XML 回滚发现第三方内容。", "rollback",
                    xml.RelativePath, after, current.Sha, tx.TransactionId, "error");
                continue;
            }
            var backup = tx.Backups.FirstOrDefault(b => b.OperationId == "xml-" + xml.RelativePath);
            if (backup?.BackupRelativePath is null)
            {
                external.Add(xml.RelativePath);
                diagnostics.Add("BACKUP_FAILED", "XML 回滚缺少备份。", "rollback", xml.RelativePath,
                    xml.BeforeSha256, current.Sha, tx.TransactionId, "error");
                continue;
            }
            try
            {
                RestoreFromBackup(tx, backup, target, xml.BeforeSha256!);
                diagnostics.Add("ROLLED_BACK", "已还原原 AddIns.xml 字节。", "rollback", xml.RelativePath,
                    xml.BeforeSha256, Hashing.Sha256File(target), tx.TransactionId);
            }
            catch (Exception ex)
            {
                external.Add(xml.RelativePath);
                diagnostics.Add("RECOVERY_REQUIRED", $"XML 还原失败：{ex.Message}", "rollback",
                    xml.RelativePath, xml.BeforeSha256, current.Sha, tx.TransactionId, "error");
            }
        }
        CleanupEmptyCreatedDirectories(tx, userRoot, gameRoot);
        tx.Phase = external.Count == 0 ? TransactionPhase.RolledBack : TransactionPhase.RecoveryRequired;
        tx.RecoveryMessage = external.Count == 0
            ? "已自动回滚到事务前状态。"
            : "存在第三方改动或备份不可读；保留具体文件供处理。";
        _store.Save(tx);
        diagnostics.Add(external.Count == 0 ? "ROLLBACK_COMPLETE" : "RECOVERY_REQUIRED",
            tx.RecoveryMessage, "rollback", transactionId: tx.TransactionId,
            severity: external.Count == 0 ? "info" : "error");
        WriteDiagnostics(tx, diagnostics);
        return new RollbackOutcome(external.Count > 0, external);
    }

    public UndoPreview PreviewUndo(string transactionId, AppProfile profile)
    {
        var tx = _store.Load(transactionId) ?? throw new InvalidOperationException("找不到事务。");
        var preview = new UndoPreview { TransactionId = transactionId };
        if (!ProfileScope.Matches(profile, tx.ProfileKey, tx.GameRoot, tx.UserRoot))
        {
            preview.Blockers.Add(new PlanBlocker
            {
                Code = "PROFILE_MISMATCH",
                Message = "该事务属于另一套 GAME/USER 根，不能从当前配置撤销。"
            });
            return preview;
        }
        if (!tx.CommitMarker || tx.Phase != TransactionPhase.Committed)
        {
            preview.Blockers.Add(new PlanBlocker
            {
                Code = "NOT_COMMITTED", Message = "只有已提交事务可以撤销。"
            });
            return preview;
        }
        var profileKey = ProfileScope.ComputeKey(profile);
        var gameRoot = tx.GameRoot ?? profile.GameRoot;
        var userRoot = tx.UserRoot ?? profile.UserRoot;
        var plan = tx.Plan ?? throw new InvalidDataException("事务缺少计划。");
        var ownership = new OwnershipStore(_dataRoot, profileKey).LoadForProfile(profileKey);
        foreach (var op in plan.FileOps.Where(o => o.Action != FileAction.NoOp))
        {
            var root = op.Root == RootKind.User ? userRoot : gameRoot;
            var target = Path.Combine(root, op.RelativePath.Replace('/', Path.DirectorySeparatorChar));
            var current = CurrentTarget(target);
            if (op.Action == FileAction.Add)
            {
                if (!current.Exists)
                {
                    preview.Blockers.Add(new PlanBlocker
                    {
                        Code = "EXTERNAL_CHANGE", Message = "事务新增的文件已被外部删除，不能静默重建。",
                        RelativePath = op.RelativePath
                    });
                }
                else if (!string.Equals(current.Sha, op.AfterSha256, StringComparison.OrdinalIgnoreCase))
                {
                    preview.Blockers.Add(new PlanBlocker
                    {
                        Code = "EXTERNAL_CHANGE", Message = "文件在安装后被外部修改；保留外部版本。",
                        RelativePath = op.RelativePath
                    });
                }
            }
            else if (op.Action is FileAction.Replace or FileAction.Remove)
            {
                if (op.Action == FileAction.Replace &&
                    (!current.Exists || !string.Equals(current.Sha, op.AfterSha256,
                        StringComparison.OrdinalIgnoreCase)))
                {
                    preview.Blockers.Add(new PlanBlocker
                    {
                        Code = "EXTERNAL_CHANGE", Message = "文件在安装后被外部修改；保留外部版本。",
                        RelativePath = op.RelativePath
                    });
                }
                if (op.Action == FileAction.Remove && current.Exists)
                {
                    preview.Blockers.Add(new PlanBlocker
                    {
                        Code = "EXTERNAL_CHANGE", Message = "本应被移除的文件又被创建；不能静默覆盖。",
                        RelativePath = op.RelativePath
                    });
                }
                if (op.BeforeSha256 is not null)
                {
                    var backupError = VerifyBackup(tx, op.OperationId, op.BeforeSha256);
                    if (backupError is not null)
                        preview.Blockers.Add(new PlanBlocker
                        {
                            Code = "BACKUP_FAILED", Message = backupError,
                            RelativePath = op.RelativePath
                        });
                }
            }
            var own = ownership.FirstOrDefault(r =>
                OwnershipStore.Key(profileKey, r.Root, r.RelativePath) ==
                OwnershipStore.Key(profileKey, op.Root, op.RelativePath));
            // Earlier owners are restored by the undo snapshot. Only later claims block undo.
            var priorIds = tx.OwnershipBefore.FirstOrDefault(x => x.Root == op.Root &&
                string.Equals(x.RelativePath, op.RelativePath, StringComparison.OrdinalIgnoreCase))
                ?.Record?.TransactionIds;
            if (own is not null && own.TransactionIds.Any(t =>
                    !string.Equals(t, transactionId, StringComparison.OrdinalIgnoreCase) &&
                    priorIds?.Contains(t, StringComparer.OrdinalIgnoreCase) != true))
            {
                preview.Blockers.Add(new PlanBlocker
                {
                    Code = "DEPENDENT_TRANSACTION",
                    Message = "后续事务仍引用此文件；请先撤销较新事务或保留共享内容。",
                    RelativePath = op.RelativePath
                });
            }
        }
        foreach (var xml in plan.XmlFiles.Where(x => x.Changed))
        {
            var target = Path.Combine(userRoot, xml.RelativePath.Replace('/', Path.DirectorySeparatorChar));
            var current = CurrentTarget(target);
            if (xml.Delete)
            {
                if (current.Exists) preview.Blockers.Add(new PlanBlocker
                {
                    Code = "EXTERNAL_CHANGE", Message = "AddIns.xml 在撤销预览前被重新创建。",
                    RelativePath = xml.RelativePath
                });
            }
            else if (!current.Exists || !string.Equals(current.Sha, tx.XmlAfterSha256,
                         StringComparison.OrdinalIgnoreCase))
            {
                preview.Blockers.Add(new PlanBlocker
                {
                    Code = "EXTERNAL_CHANGE", Message = "AddIns.xml 在事务后被外部修改；保留现场。",
                    RelativePath = xml.RelativePath
                });
            }
            if (xml.FileExists && xml.BeforeSha256 is not null)
            {
                var backupError = VerifyBackup(tx, "xml-" + xml.RelativePath, xml.BeforeSha256);
                if (backupError is not null)
                    preview.Blockers.Add(new PlanBlocker
                    {
                        Code = "BACKUP_FAILED", Message = backupError,
                        RelativePath = xml.RelativePath
                    });
            }
        }
        preview.Blockers = preview.Blockers.GroupBy(b => b.Code + b.RelativePath).Select(g => g.First()).ToList();
        preview.ExternalChanges = preview.Blockers.Where(b => b.Code == "EXTERNAL_CHANGE")
            .Select(b => b.RelativePath ?? "").Where(s => s.Length > 0).ToList();
        return preview;
    }

    public ApplyResult Undo(string transactionId, AppProfile profile, ApplyOptions? options = null)
    {
        var preview = PreviewUndo(transactionId, profile);
        if (!preview.CanUndo)
            return new ApplyResult
            {
                Success = false, ErrorCode = "UNDO_BLOCKED",
                Message = "撤销预览存在阻塞项；未改动任何文件。",
                AffectedFiles = preview.ExternalChanges
            };
        var tx = _store.Load(transactionId)!;
        var undoPlan = BuildUndoPlan(tx, profile);
        options ??= new ApplyOptions();
        options.UndoOfTransactionId = transactionId;
        var result = ApplyInternal(undoPlan, profile, options,
            InternalPlanTrust.VerifiedUndo, tx);
        if (result.Success && result.TransactionId is not null)
        {
            var undoRecord = _store.Load(result.TransactionId);
            if (undoRecord is not null)
            {
                // Durability boundary: if the process dies here, the committed undo
                // transaction carries UndoOfTransactionId and recovery performs this step.
                CrashInjector.Hit("after_undo_commit");
                try
                {
                    RestoreOwnershipAfterUndo(undoRecord, profile);
                }
                catch (Exception ex)
                {
                    result.Success = false;
                    result.RecoveryRequired = true;
                    result.ErrorCode = "RECOVERY_REQUIRED";
                    result.Message = "撤销已提交，但拥有权恢复未完成；重启恢复会继续。 " + ex.Message;
                }
            }
            // 原安装新建的文件夹在撤销后若已经空了，一并删掉，不留空壳文件夹。
            if (result.Success) CleanupEmptyCreatedDirectories(tx, profile.UserRoot, profile.GameRoot);
        }
        return result;
    }

    private void RestoreOwnershipAfterUndo(TransactionRecord undoTx, AppProfile profile)
    {
        if (string.IsNullOrWhiteSpace(undoTx.UndoOfTransactionId) || undoTx.UndoOwnershipRestored)
            return;
        var profileKey = string.IsNullOrWhiteSpace(undoTx.ProfileKey)
            ? ProfileScope.ComputeKey(profile)
            : undoTx.ProfileKey;
        var store = new OwnershipStore(_dataRoot, profileKey);
        var original = _store.Load(undoTx.UndoOfTransactionId);
        if (original is not null && original.OwnershipBefore.Count > 0)
            store.ReplaceWithSnapshot(profileKey, original.OwnershipBefore);
        else
        {
            // 1.0.0 undo sources have no ownership snapshot. Remove only this profile's
            // references; do not guess another configuration's state.
            store.RemoveTransaction(undoTx.UndoOfTransactionId, profileKey);
            store.RemoveTransaction(undoTx.TransactionId, profileKey);
        }
        undoTx.UndoOwnershipRestored = true;
        _store.Save(undoTx);
    }

    private string? VerifyBackup(TransactionRecord tx, string operationId, string expectedSha)
    {
        var backup = tx.Backups.FirstOrDefault(b => b.OperationId == operationId && b.Verified);
        if (backup?.BackupRelativePath is null) return "缺少可验证的安装前备份。";
        var path = Path.Combine(_store.DirectoryFor(tx.TransactionId),
            backup.BackupRelativePath.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(path)) return "安装前备份文件已丢失。";
        var actual = Hashing.Sha256File(path);
        return string.Equals(actual, expectedSha, StringComparison.OrdinalIgnoreCase)
            ? null
            : "安装前备份哈希不符；拒绝用损坏备份覆盖。";
    }

    private ApplyResult? ValidateUndoPlan(DeploymentPlan undoPlan,
        TransactionRecord original, AppProfile profile)
    {
        var originalPlan = original.Plan ??
                           throw new InvalidDataException("原事务缺少计划。");
        if (undoPlan.FileOps.Count !=
            originalPlan.FileOps.Count(o => o.Action != FileAction.NoOp))
            return Fail("UNDO_PLAN_INVALID", "撤销文件操作数量与原事务不一致。");
        foreach (var op in undoPlan.FileOps)
        {
            var source = originalPlan.FileOps.FirstOrDefault(o =>
                o.Root == op.Root &&
                o.RelativePath.Equals(op.RelativePath, StringComparison.OrdinalIgnoreCase));
            if (source is null)
                return Fail("UNDO_PLAN_INVALID",
                    $"撤销计划包含原事务之外的目标：{op.RelativePath}");
            var valid = false;
            if (source.Action == FileAction.Add)
                valid = op.Action == FileAction.Remove &&
                        string.Equals(op.BeforeSha256, source.AfterSha256,
                            StringComparison.OrdinalIgnoreCase) &&
                        op.AfterSha256 is null;
            else if (source.Action == FileAction.Replace)
                valid = op.Action == FileAction.Replace &&
                        string.Equals(op.BeforeSha256, source.AfterSha256,
                            StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(op.AfterSha256, source.BeforeSha256,
                            StringComparison.OrdinalIgnoreCase);
            else if (source.Action == FileAction.Remove)
                valid = op.Action == FileAction.Add &&
                        op.BeforeSha256 is null &&
                        string.Equals(op.AfterSha256, source.BeforeSha256,
                            StringComparison.OrdinalIgnoreCase);
            if (!valid)
                return Fail("UNDO_PLAN_INVALID",
                    $"撤销操作与原事务不互逆：{op.RelativePath}");
            if (op.AfterSha256 is not null)
            {
                if (string.IsNullOrWhiteSpace(op.SourcePath) || !File.Exists(op.SourcePath))
                    return Fail("UNDO_PLAN_INVALID", $"撤销源备份不存在：{op.RelativePath}");
                var txDir = Path.GetFullPath(_store.DirectoryFor(original.TransactionId))
                    .TrimEnd(Path.DirectorySeparatorChar);
                var sourcePath = Path.GetFullPath(op.SourcePath);
                if (!SafePath.IsWithin(txDir, sourcePath))
                    return Fail("UNDO_PLAN_INVALID",
                        $"撤销源不在本事务备份目录：{op.RelativePath}");
            }
        }
        foreach (var xml in undoPlan.XmlFiles)
        {
            if (!originalPlan.XmlFiles.Any(x => x.Changed &&
                    x.RelativePath.Equals(xml.RelativePath, StringComparison.OrdinalIgnoreCase)))
                return Fail("UNDO_PLAN_INVALID",
                    $"撤销计划包含原事务之外的 XML：{xml.RelativePath}");
        }
        foreach (var xml in originalPlan.XmlFiles.Where(x => x.Changed))
        {
            if (!undoPlan.XmlFiles.Any(x =>
                    x.RelativePath.Equals(xml.RelativePath, StringComparison.OrdinalIgnoreCase)))
                return Fail("UNDO_PLAN_INVALID",
                    $"撤销计划遗漏原事务 XML：{xml.RelativePath}");
        }
        return null;
    }

    private DeploymentPlan BuildUndoPlan(TransactionRecord tx, AppProfile profile)
    {
        var original = tx.Plan ?? throw new InvalidDataException("事务缺少计划。");
        var gameRoot = tx.GameRoot ?? profile.GameRoot;
        var userRoot = tx.UserRoot ?? profile.UserRoot;
        var plan = new DeploymentPlan
        {
            Kind = "undo",
            ProfileId = profile.ProfileId,
            Title = "撤销：" + original.Title,
            LanguageMode = original.LanguageMode,
            SelectedComponents = original.SelectedComponents.ToList(),
            Notes = ["撤销事务使用新备份，可恢复撤销本身。"]
        };
        foreach (var op in original.FileOps.Where(o => o.Action != FileAction.NoOp))
        {
            var target = Path.Combine((op.Root == RootKind.User ? userRoot : gameRoot),
                op.RelativePath.Replace('/', Path.DirectorySeparatorChar));
            if (op.Action == FileAction.Add)
            {
                plan.FileOps.Add(new FileOperation
                {
                    OperationId = "undo-" + op.OperationId,
                    Root = op.Root,
                    RelativePath = op.RelativePath,
                    Action = FileAction.Remove,
                    BeforeSha256 = op.AfterSha256,
                    AfterSha256 = null,
                    ComponentId = op.ComponentId,
                    Note = "撤销本事务新增的文件。"
                });
                continue;
            }
            var backup = tx.Backups.FirstOrDefault(b => b.OperationId == op.OperationId)
                         ?? throw new InvalidDataException($"缺少撤销源：{op.RelativePath}");
            var backupPath = Path.Combine(_store.DirectoryFor(tx.TransactionId),
                backup.BackupRelativePath!.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(backupPath) ||
                !string.Equals(Hashing.Sha256File(backupPath), op.BeforeSha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"安装前备份不可读：{op.RelativePath}");
            plan.FileOps.Add(new FileOperation
            {
                OperationId = "undo-" + op.OperationId,
                Root = op.Root,
                RelativePath = op.RelativePath,
                Action = op.Action == FileAction.Replace ? FileAction.Replace : FileAction.Add,
                BeforeSha256 = op.Action == FileAction.Remove ? null : op.AfterSha256,
                AfterSha256 = op.BeforeSha256,
                SourceId = "undo-backup",
                SourcePath = backupPath,
                SourceMember = null,
                ComponentId = op.ComponentId,
                Length = backup.Length,
                Note = "从安装前备份还原。"
            });
        }
        foreach (var xml in original.XmlFiles.Where(x => x.Changed))
        {
            var target = Path.Combine(userRoot, xml.RelativePath.Replace('/', Path.DirectorySeparatorChar));
            if (!xml.FileExists)
            {
                plan.XmlFiles.Add(new XmlFileProjection
                {
                    RelativePath = xml.RelativePath,
                    FileExists = true,
                    BeforeSha256 = tx.XmlAfterSha256,
                    ProjectedAfterSha256 = null,
                    ProjectedAfterBase64 = null,
                    Delete = true,
                    Changed = true
                });
                continue;
            }
            var backup = tx.Backups.FirstOrDefault(b => b.OperationId == "xml-" + xml.RelativePath)
                         ?? throw new InvalidDataException("缺少 AddIns.xml 原始备份。");
            var backupPath = Path.Combine(_store.DirectoryFor(tx.TransactionId),
                backup.BackupRelativePath!.Replace('/', Path.DirectorySeparatorChar));
            var bytes = File.ReadAllBytes(backupPath);
            if (!string.Equals(Hashing.Sha256Bytes(bytes), xml.BeforeSha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("AddIns.xml 备份哈希无效。");
            plan.XmlFiles.Add(new XmlFileProjection
            {
                RelativePath = xml.RelativePath,
                FileExists = true,
                BeforeSha256 = tx.XmlAfterSha256,
                ProjectedAfterSha256 = xml.BeforeSha256,
                ProjectedAfterBase64 = Convert.ToBase64String(bytes),
                Changed = true
            });
        }
        plan.SourceHashes = plan.FileOps.Where(o => o.AfterSha256 is not null).Select(o => o.AfterSha256!)
            .Concat(plan.XmlFiles.Where(x => x.ProjectedAfterSha256 is not null)
                .Select(x => x.ProjectedAfterSha256!)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        ComputeUndoDisk(plan, profile, tx);
        PlanFingerprint.Apply(plan, profile);
        return plan;
    }

    private void ComputeUndoDisk(DeploymentPlan plan, AppProfile profile, TransactionRecord original)
    {
        var bytes = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        var dataVol = FileSystemUtil.CanonicalVolume(_dataRoot);
        void Add(string v, long n) { if (n > 0) bytes[v] = bytes.GetValueOrDefault(v) + n; }
        foreach (var op in plan.FileOps)
        {
            var root = op.Root == RootKind.User ? profile.UserRoot : profile.GameRoot;
            if (op.Action is FileAction.Add or FileAction.Replace)
            {
                Add(FileSystemUtil.CanonicalVolume(root), op.Length);
                Add(dataVol, op.Length * 2);
            }
            if (op.Action == FileAction.Remove && op.BeforeSha256 is not null)
                Add(dataVol, new FileInfo(Path.Combine(
                    op.Root == RootKind.User ? profile.UserRoot : profile.GameRoot,
                    op.RelativePath.Replace('/', Path.DirectorySeparatorChar))).Length);
        }
        plan.BytesRequiredByVolume = bytes;
    }

    /// <summary>
    /// Retry a single RECOVERY_REQUIRED transaction after the player manually resolved the
    /// external third-party file. Still re-checks every hash; never overwrites a third version.
    /// </summary>
    public RecoveryResult RetryRecovery(string transactionId, AppProfile profile)
    {
        var result = new RecoveryResult();
        var tx = _store.Load(transactionId);
        if (tx is null)
            return new RecoveryResult { Success = false, ErrorCode = "NOT_FOUND", Messages = ["找不到事务。"] };
        if (!ProfileScope.Matches(profile, tx.ProfileKey, tx.GameRoot, tx.UserRoot))
            return new RecoveryResult
            {
                Success = false, ErrorCode = "PROFILE_MISMATCH",
                Messages = ["该事务不属于当前 GAME/USER 根。"]
            };
        if (tx.Phase != TransactionPhase.RecoveryRequired)
            return new RecoveryResult
            {
                Success = false, ErrorCode = "NOT_RECOVERY_REQUIRED",
                Messages = ["事务不处于 RECOVERY_REQUIRED 状态。"]
            };
        lock (ProcessGate)
        {
            WriteLock? writeLock = null;
            try
            {
                writeLock = WriteLock.Acquire(_dataRoot);
                if (_gameProbe.IsGameRunning())
                    return new RecoveryResult
                    {
                        Success = false, ErrorCode = "GAME_RUNNING",
                        Messages = ["游戏正在运行；恢复写入已推迟。"]
                    };
                var diagnostics = new DiagnosticRecorder(profile);
                var rb = Rollback(tx, diagnostics, "玩家确认外部文件已处理后重试恢复。");
                result.Success = !rb.RecoveryRequired;
                result.ErrorCode = rb.RecoveryRequired ? "RECOVERY_REQUIRED" : null;
                result.ProcessedTransactions.Add(transactionId);
                if (rb.RecoveryRequired)
                {
                    result.RecoveryRequiredFiles.AddRange(rb.ExternalFiles);
                    result.Messages.Add("仍有第三方内容；未覆盖，保留恢复状态。");
                }
                else result.Messages.Add("重试恢复完成，已回到事务前状态。");
                WriteDiagnostics(tx, diagnostics);
                return result;
            }
            catch (Exception ex)
            {
                return new RecoveryResult { Success = false, ErrorCode = MapError(ex), Messages = [ex.Message] };
            }
            finally { try { writeLock?.Dispose(); } catch { } }
        }
    }

    public RecoveryResult Recover(AppProfile? profile = null)
    {
        var result = new RecoveryResult();
        var all = _store.LoadAll()
            .Where(t => profile is null ||
                        ProfileScope.Matches(profile, t.ProfileKey, t.GameRoot, t.UserRoot))
            .ToList();
        var manual = all.Where(t => t.Phase == TransactionPhase.RecoveryRequired).ToList();
        var pending = all.Where(t =>
                (t.CommitMarker && !t.MetadataFinalized) ||
                (t.CommitMarker && t.UndoOfTransactionId is not null && !t.UndoOwnershipRestored) ||
                (!t.CommitMarker && t.Phase is not (TransactionPhase.RolledBack or
                    TransactionPhase.RecoveryRequired)))
            .ToList();
        if (manual.Count > 0)
        {
            result.Success = false;
            result.ErrorCode = "RECOVERY_REQUIRED";
            foreach (var tx in manual)
            {
                result.Messages.Add($"事务 {tx.TransactionId} 需要人工处理：{tx.RecoveryMessage}");
                result.RecoveryRequiredFiles.AddRange(tx.Plan?.FileOps
                    .Select(o => o.RelativePath) ?? Array.Empty<string>());
            }
        }
        if (pending.Count == 0)
        {
            if (manual.Count == 0) result.Success = true;
            return result;
        }
        lock (ProcessGate)
        {
            WriteLock? writeLock = null;
            try
            {
                writeLock = WriteLock.Acquire(_dataRoot);
                if (_gameProbe.IsGameRunning())
                {
                    result.Success = false;
                    result.ErrorCode = "GAME_RUNNING";
                    result.Messages.Add("游戏正在运行，恢复写入已推迟。");
                    return result;
                }
                var diagnostics = new DiagnosticRecorder(profile);
                foreach (var tx in pending.OrderBy(t => t.CreatedUtc))
                {
                    if (tx.CommitMarker)
                    {
                        FinalizeMetadata(tx, diagnostics);
                        if (tx.UndoOfTransactionId is not null && !tx.UndoOwnershipRestored)
                        {
                            var undoProfile = profile ?? new AppProfile
                            {
                                GameRoot = tx.GameRoot ?? "",
                                UserRoot = tx.UserRoot ?? "",
                                DataRoot = _dataRoot
                            };
                            RestoreOwnershipAfterUndo(tx, undoProfile);
                            result.Messages.Add("补写撤销后的拥有权恢复。");
                        }
                        else result.Messages.Add("补写已提交事务的拥有权元数据。");
                        result.ProcessedTransactions.Add(tx.TransactionId);
                        result.Success = true;
                        continue;
                    }
                    var rb = Rollback(tx, diagnostics, "启动时发现未提交事务。");
                    result.ProcessedTransactions.Add(tx.TransactionId);
                    if (rb.RecoveryRequired)
                    {
                        result.RecoveryRequiredFiles.AddRange(rb.ExternalFiles);
                        result.Messages.Add($"事务 {tx.TransactionId} 回滚遇到外部改动。");
                    }
                    else result.Messages.Add($"事务 {tx.TransactionId} 已收敛到事务前状态。");
                    result.Success = !rb.RecoveryRequired;
                }
                if (result.RecoveryRequiredFiles.Count > 0 || manual.Count > 0)
                {
                    result.Success = false;
                    result.ErrorCode = "RECOVERY_REQUIRED";
                }
                return result;
            }
            catch (Exception ex)
            {
                return new RecoveryResult
                {
                    Success = false, ErrorCode = MapError(ex),
                    Messages = [ex.Message]
                };
            }
            finally { try { writeLock?.Dispose(); } catch { } }
        }
    }

    private void RestoreFromBackup(TransactionRecord tx, BackupRecord backup, string target, string expectedSha)
    {
        var backupPath = Path.Combine(_store.DirectoryFor(tx.TransactionId),
            backup.BackupRelativePath!.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(backupPath)) throw new FileNotFoundException("备份文件缺失。", backupPath);
        if (!string.Equals(Hashing.Sha256File(backupPath), expectedSha, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("备份哈希不符。");
        var dir = Path.GetDirectoryName(target)!;
        Directory.CreateDirectory(dir);
        var temp = Path.Combine(dir, "." + Path.GetFileName(target) + "." + Guid.NewGuid().ToString("N") + ".restore");
        CopyDurable(backupPath, temp);
        try
        {
            if (File.Exists(target))
                File.Replace(temp, target, null, ignoreMetadataErrors: true);
            else
                File.Move(temp, target);
        }
        finally { if (File.Exists(temp)) { try { File.Delete(temp); } catch { } } }
        if (!string.Equals(Hashing.Sha256File(target), expectedSha, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("还原后哈希不符。");
    }

    private void EnsureDirectoryWithTracking(string dir, AppProfile profile, TransactionRecord tx)
    {
        var missing = new Stack<string>();
        var current = Path.GetFullPath(dir);
        while (!Directory.Exists(current))
        {
            missing.Push(current);
            var parent = Path.GetDirectoryName(current);
            if (parent is null) break;
            current = parent;
        }
        Directory.CreateDirectory(dir);
        foreach (var path in missing)
        {
            if (SafePath.IsWithin(profile.UserRoot, path) || SafePath.IsWithin(profile.GameRoot, path))
                if (!tx.CreatedDirectories.Contains(path, StringComparer.OrdinalIgnoreCase))
                    tx.CreatedDirectories.Add(path);
        }
    }

    private static void CleanupEmptyCreatedDirectories(TransactionRecord tx, string userRoot, string gameRoot)
    {
        foreach (var dir in tx.CreatedDirectories.OrderByDescending(d => d.Length))
        {
            try
            {
                if (!Directory.Exists(dir)) continue;
                if (SafePath.IsWithin(userRoot, dir) || SafePath.IsWithin(gameRoot, dir))
                    if (!Directory.EnumerateFileSystemEntries(dir).Any())
                        Directory.Delete(dir);
            }
            catch { }
        }
    }

    private static void CopyDurable(string source, string destination)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read,
            128 * 1024, FileOptions.SequentialScan);
        using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.Read,
            128 * 1024, FileOptions.WriteThrough);
        input.CopyTo(output);
        output.Flush(true);
    }

    private void TryDeleteStaging(TransactionRecord tx)
    {
        try
        {
            var path = _store.StagingRoot(tx.TransactionId);
            if (Directory.Exists(path)) Directory.Delete(path, true);
        }
        catch { }
    }

    private void WriteDiagnostics(TransactionRecord tx, DiagnosticRecorder diagnostics)
    {
        try
        {
            diagnostics.WriteTo(Path.Combine(_store.DirectoryFor(tx.TransactionId), "diagnostics.json"));
            var redacted = new StringBuilder();
            foreach (var e in diagnostics.Events)
            {
                redacted.AppendLine($"{e.Utc:O}\t{e.TransactionId}\t{e.Stage}\t{e.Code}\t" +
                                    $"{e.RelativePath}\t{e.ExpectedSha256}\t{e.ActualSha256}\t{e.MessageZh}");
            }
            File.WriteAllText(Path.Combine(_store.DirectoryFor(tx.TransactionId), "diagnostics.tsv"),
                redacted.ToString(), new UTF8Encoding(false));
        }
        catch { }
    }

    private static string ResolveTarget(AppProfile profile, RootKind root, string relative)
    {
        var baseRoot = root == RootKind.User ? profile.UserRoot : profile.GameRoot;
        var path = SafePath.CombineUnderRoot(baseRoot, relative);
        SafePath.EnsureNoEscapingReparsePoint(baseRoot, path);
        return path;
    }

    private static (bool Exists, string? Sha) CurrentTarget(string path) =>
        File.Exists(path) ? (true, Hashing.Sha256File(path)) : (false, null);

    private static (bool Exists, string? Sha) CurrentSha(AppProfile profile, FileOperation op)
    {
        var root = op.Root == RootKind.User ? profile.UserRoot : profile.GameRoot;
        var path = Path.Combine(root, op.RelativePath.Replace('/', Path.DirectorySeparatorChar));
        return CurrentTarget(path);
    }

    private static ApplyResult Fail(string code, string message) =>
        new() { Success = false, ErrorCode = code, Message = message };

    private static string MapError(Exception ex) => ex switch
    {
        PathSafetyException p => p.Code,
        ArchiveToolException a => a.Code,
        WriteLockException w => w.Code,
        BackupException b => b.Code,
        LaaCommitException l => l.Code,
        OperationCanceledException => "CANCELLED",
        UnauthorizedAccessException => "PERMISSION_DENIED",
        DirectoryNotFoundException => "PATH_INVALID",
        FileNotFoundException => "PATH_INVALID",
        InvalidDataException => "DATA_MISMATCH",
        IOException => "IO_ERROR",
        _ => "UNEXPECTED_ERROR"
    };

    private sealed record RollbackOutcome(bool RecoveryRequired, IReadOnlyList<string> ExternalFiles);
}

public sealed class BackupException : Exception
{
    public string Code { get; }
    public BackupException(string code, string message) : base(message) => Code = code;
}
