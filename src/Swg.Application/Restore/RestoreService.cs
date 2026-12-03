using System.Globalization;
using System.Text.Json;
using Swg.Application.Abstractions;
using Swg.Application.Library;
using Swg.Application.Protection;

namespace Swg.Application.Restore;

public sealed record RestorePlanSummary(
    bool Planned,
    long? PlanId,
    string? Reason,
    int FileCount,
    long TotalBytes,
    string? BackupRoot,
    string? TargetDirectory);

public sealed record RestoreOutcome(
    string Status,
    int Restored,
    int Failed,
    IReadOnlyList<string> Issues)
{
    /// <summary>恢复后的保护重建结果。它和"恢复成功"是两个维度，互不覆盖。</summary>
    public ProtectionRebuildOutcome? Protection { get; init; }
}

/// <summary>
/// 恢复中心（《01 核心保护系统》§七，《06 技术架构》§9）。
///
/// 硬规则：
/// 1. 只有**验证通过的独立备份**能作为来源；未校验的来源不得用于恢复。
/// 2. 先写临时文件并校验 SHA-256，通过了才顶替目标；校验不过一律不动目标。
/// 3. 目标已存在时，先把原文件改名留档（`.swg-bak-时间`），不删除、不覆盖。
/// 4. 中途失败逐文件记录，整体标 needs_review；不假装成功，也不回滚成"看起来干净"。
/// </summary>
public sealed class RestoreService(
    IProtectionRepository protections,
    IRestoreRepository plans,
    IFileTree tree,
    IFileHasher hasher,
    IFileCopyGateway copier,
    IFileMoveGateway mover,
    WorkshopContentLocator locator,
    IClock clock,
    IAppLogger logger,
    RestoreProtectionService? protectionRebuild = null)
{
    private const string BackupSuffix = ".swg-bak-";
    private const string TempSuffix = ".swg-restore.tmp";

    /// <summary>校验失败时把取到的坏样本留在这里，供事后查证（不是静默删除）。</summary>
    private const string BadSuffix = ".swg-bad-";

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = false };

    public RestorePlanSummary BuildPlan(long modId, long appId, long workshopId)
    {
        var records = protections.ListByModAsync(modId, CancellationToken.None).GetAwaiter().GetResult();
        var backup = records
            .Where(record => record.Kind == "independent" && record.VerifyState == "verified")
            .OrderByDescending(record => record.CreatedAt)
            .FirstOrDefault();

        if (backup is null)
        {
            return Refuse("没有验证通过的独立备份；未校验的来源不能用于恢复");
        }

        var manifestText = tree.ReadAllText(Path.Combine(backup.Root, "manifest.json"));
        if (manifestText is null)
        {
            return Refuse("备份清单不可读（manifest.json 缺失或读不出来）");
        }

        SortedDictionary<string, string>? manifest;
        try
        {
            manifest = JsonSerializer.Deserialize<SortedDictionary<string, string>>(manifestText);
        }
        catch (JsonException)
        {
            manifest = null;
        }

        if (manifest is null || manifest.Count == 0)
        {
            return Refuse("备份清单为空或格式不正确");
        }

        var target = locator.Find(modId, appId, workshopId);
        if (target is null)
        {
            return Refuse("本地内容目录不存在，恢复目标无法确定");
        }

        var files = manifest
            .Select(pair => new RestoreFile(pair.Key, pair.Value, tree.ListFiles(backup.Root)
                .FirstOrDefault(entry => entry.RelativePath == pair.Key)?.SizeBytes ?? 0))
            .ToList();

        var planJson = JsonSerializer.Serialize(
            new RestorePlanPayload(backup.Root, target, files),
            JsonOptions);

        var totalBytes = files.Sum(file => file.SizeBytes);
        var planId = plans
            .CreatePlanAsync(
                new RestorePlanRecord(0, clock.UtcNow, "execute", files.Count, totalBytes, "planned", planJson),
                files
                    .Select(file => new RestoreItemRecord(
                        0,
                        0,
                        modId,
                        "independent_backup",
                        Path.Combine(backup.Root, file.RelativePath),
                        Path.Combine(target, file.RelativePath),
                        1,
                        "planned",
                        null))
                    .ToList(),
                CancellationToken.None)
            .GetAwaiter()
            .GetResult();

        logger.Info("restore.plan", "已生成恢复计划", new Dictionary<string, object?>
        {
            ["modId"] = modId,
            ["planId"] = planId,
            ["files"] = files.Count,
            ["bytes"] = totalBytes,
        });

        return new RestorePlanSummary(true, planId, null, files.Count, totalBytes, backup.Root, target);
    }

    public RestoreOutcome Execute(long planId)
    {
        var plan = plans.GetPlanAsync(planId, CancellationToken.None).GetAwaiter().GetResult();
        if (plan is null)
        {
            return new RestoreOutcome("failed", 0, 0, ["计划不存在"]);
        }

        RestorePlanPayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<RestorePlanPayload>(plan.PlanJson);
        }
        catch (JsonException)
        {
            payload = null;
        }

        if (payload is null)
        {
            return new RestoreOutcome("failed", 0, 0, ["计划内容不可解析"]);
        }

        plans.UpdatePlanStatusAsync(planId, "running", CancellationToken.None).GetAwaiter().GetResult();

        var items = plans.ListItemsAsync(planId, CancellationToken.None).GetAwaiter().GetResult();
        var stamp = clock.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        var issues = new List<string>();
        var restored = 0;
        var failed = 0;
        var restoredFiles = new List<RestoredFile>();

        foreach (var item in items)
        {
            var relative = Path.GetRelativePath(payload.BackupRoot, item.SourcePath);
            var expected = payload.Files.FirstOrDefault(file => file.RelativePath == relative)?.Sha256;

            if (!IsInside(payload.TargetDirectory, item.TargetPath) || expected is null)
            {
                failed++;
                issues.Add($"{relative}：目标越界或缺少哈希，已跳过");
                plans.UpdateItemAsync(item.Id, "failed", "unsafe_path", CancellationToken.None).GetAwaiter().GetResult();
                continue;
            }

            var directory = Path.GetDirectoryName(item.TargetPath);
            if (!string.IsNullOrEmpty(directory))
            {
                tree.EnsureDirectory(directory);
            }

            var tempPath = item.TargetPath + TempSuffix;
            if (!copier.TryCopy(item.SourcePath, tempPath, out var copyError))
            {
                failed++;
                issues.Add($"{relative}：复制到临时文件失败（{copyError}）");
                plans.UpdateItemAsync(item.Id, "failed", copyError, CancellationToken.None).GetAwaiter().GetResult();
                continue;
            }

            var hash = hasher.TryHash(tempPath);
            if (!hash.Success || !string.Equals(hash.Sha256, expected, StringComparison.OrdinalIgnoreCase))
            {
                failed++;
                issues.Add($"{relative}：临时文件校验不通过（{(hash.Success ? "content_mismatch" : hash.Error)}）");
                // 保留失败的临时文件（改名留证），不删除；目标一个字节都没动。
                mover.TryMove(tempPath, item.TargetPath + BadSuffix + stamp, out _);
                plans.UpdateItemAsync(item.Id, "failed", "content_mismatch", CancellationToken.None).GetAwaiter().GetResult();
                continue;
            }

            if (tree.DirectoryExists(item.TargetPath))
            {
                failed++;
                issues.Add($"{relative}：目标位置是目录，已跳过");
                plans.UpdateItemAsync(item.Id, "failed", "target_is_directory", CancellationToken.None).GetAwaiter().GetResult();
                continue;
            }

            var preserved = false;
            var backupPath = item.TargetPath + BackupSuffix + stamp;
            if (tree.FileExists(item.TargetPath))
            {
                if (!mover.TryMove(item.TargetPath, backupPath, out var moveError))
                {
                    failed++;
                    issues.Add($"{relative}：原文件无法留档（{moveError}），未改动目标");
                    plans.UpdateItemAsync(item.Id, "failed", moveError, CancellationToken.None).GetAwaiter().GetResult();
                    continue;
                }

                preserved = true;
            }

            if (!mover.TryMove(tempPath, item.TargetPath, out var finalError))
            {
                failed++;
                issues.Add($"{relative}：替换目标失败（{finalError}）");
                if (preserved)
                {
                    // 把原文件挪回去，至少保持"原来的状态"。
                    mover.TryMove(backupPath, item.TargetPath, out _);
                }

                plans.UpdateItemAsync(item.Id, "failed", finalError, CancellationToken.None).GetAwaiter().GetResult();
                continue;
            }

            restored++;
            restoredFiles.Add(new RestoredFile(relative, expected));
            plans.UpdateItemAsync(item.Id, "restored", null, CancellationToken.None).GetAwaiter().GetResult();
        }

        // A-023：恢复成功后按条件重建保护。失败只写保护维度，绝不影响恢复结论。
        ProtectionRebuildOutcome? protectionOutcome = null;
        if (protectionRebuild is not null && items.Count > 0 && restored + failed > 0)
        {
            try
            {
                protectionOutcome = protectionRebuild.Rebuild(
                    items[0].ModId,
                    payload.TargetDirectory,
                    restoredFiles,
                    failed == 0);
            }
            catch (Exception exception)
            {
                logger.Warn("protection.rebuild_failed", "重建保护出现异常，恢复结果不受影响", new Dictionary<string, object?>
                {
                    ["planId"] = planId,
                    ["error"] = exception.Message,
                });
                protectionOutcome = ProtectionRebuildOutcome.Skip($"重建保护出现异常：{exception.Message}");
            }
        }

        var status = failed > 0 ? "needs_review" : "succeeded";
        plans.UpdatePlanStatusAsync(planId, status, CancellationToken.None).GetAwaiter().GetResult();

        logger.Info("restore.execute", "恢复执行结束", new Dictionary<string, object?>
        {
            ["planId"] = planId,
            ["status"] = status,
            ["restored"] = restored,
            ["failed"] = failed,
        });

        return new RestoreOutcome(status, restored, failed, issues) { Protection = protectionOutcome };
    }

    private static bool IsInside(string root, string path)
    {
        var fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var fullPath = Path.GetFullPath(path);
        return fullPath.StartsWith(fullRoot, StringComparison.OrdinalIgnoreCase);
    }

    private static RestorePlanSummary Refuse(string reason)
        => new(false, null, reason, 0, 0, null, null);

    private sealed record RestoreFile(string RelativePath, string Sha256, long SizeBytes);

    private sealed record RestorePlanPayload(string BackupRoot, string TargetDirectory, IReadOnlyList<RestoreFile> Files);
}
