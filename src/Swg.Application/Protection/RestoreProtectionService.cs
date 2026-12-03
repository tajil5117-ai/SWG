using System.Globalization;
using System.IO;
using Swg.Application.Abstractions;
using Swg.Domain.Model;

namespace Swg.Application.Protection;

/// <summary>本次恢复里通过 SHA-256 校验的文件（相对路径 + 计划里的期望哈希）。</summary>
public sealed record RestoredFile(string RelativePath, string Sha256);

public sealed record ProtectionRebuildOutcome(
    bool Rebuilt,
    string? RootPath,
    int Linked,
    int Skipped,
    int Failed,
    string? Reason,
    IReadOnlyList<string> Issues)
{
    public static ProtectionRebuildOutcome Skip(string reason, string? rootPath = null)
        => new(false, rootPath, 0, 0, 0, reason, []);
}

/// <summary>
/// 恢复后条件重建硬链接（A-023 / Q-11）。
///
/// 恢复会把目标换成新文件（旧文件改名留档），旧保护目录里的链接仍指向旧数据。
/// 因此这里**不在原路径上重建**——那等于覆盖已有保护副本。做法是另起一个带时间戳的
/// 版本目录，把当前内容全部链接进去，旧目录原样保留。
///
/// 四条同时成立才动手：① 恢复整体成功；② 恢复结果复核哈希一致；③ 订阅仍可靠确认为已订阅；
/// ④ 新链接只写新目录，不删除、不覆盖任何已有保护副本。任一条不成立就跳过并单独标记保护维度，
/// 绝不影响"恢复成功"这个结论。
/// </summary>
public sealed class RestoreProtectionService(
    IProtectionRepository protections,
    IModRepository mods,
    IFileIdentityProbe identity,
    IHardLinkGateway links,
    IFileTree tree,
    IFileHasher hasher,
    IClock clock,
    IAppLogger logger)
{
    private const string RebuildMarker = "-rebuild-";

    public ProtectionRebuildOutcome Rebuild(
        long modId,
        string targetDirectory,
        IReadOnlyList<RestoredFile> restoredFiles,
        bool restoreComplete)
    {
        var record = protections
            .ListByModAsync(modId, CancellationToken.None).GetAwaiter().GetResult()
            .Where(entry => entry.Kind == "hard_link")
            .OrderByDescending(entry => entry.CreatedAt)
            .FirstOrDefault();

        // 从没建过硬链接保护：没有"重建"这回事，交给后续扫描按自动保护规则处理。
        if (record is null)
        {
            return ProtectionRebuildOutcome.Skip("该模组没有硬链接保护记录，未重建；后续扫描会按自动保护规则处理");
        }

        if (!restoreComplete)
        {
            return MarkStale(
                modId,
                record.Root,
                "本次恢复有文件失败，未自动重建保护（避免把混合状态当成已保护）");
        }

        if (!tree.DirectoryExists(record.Root))
        {
            return MarkStale(modId, record.Root, "原保护目录已不存在，无法在保留旧副本的前提下重建保护");
        }

        if (!tree.DirectoryExists(targetDirectory))
        {
            return MarkStale(modId, record.Root, "本地内容目录不存在，未重建保护");
        }

        // 条件②：恢复完再复核一次，确认磁盘上的内容仍是计划里那个哈希。
        foreach (var file in restoredFiles)
        {
            var current = hasher.TryHash(Path.Combine(targetDirectory, file.RelativePath));
            if (!current.Success
                || !current.Stable
                || !string.Equals(current.Sha256, file.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                return MarkStale(
                    modId,
                    record.Root,
                    $"恢复结果复核不通过（{file.RelativePath}），未重建保护：{(current.Success ? "content_mismatch" : current.Error)}");
            }
        }

        // 条件③：订阅必须仍是可靠确认的已订阅。
        var snapshot = mods.GetStateAsync(modId, CancellationToken.None).GetAwaiter().GetResult();
        if (snapshot?.Subscription != SubscriptionState.Subscribed)
        {
            return MarkStale(modId, record.Root, "订阅状态不是可靠确认的已订阅，未重建保护");
        }

        var files = tree.ListFiles(targetDirectory)
            .Where(file => !IsRestoreArtifact(file.RelativePath))
            .ToList();
        if (files.Count == 0)
        {
            return MarkStale(modId, record.Root, "本地内容目录为空，未重建保护");
        }

        // 先看原保护目录：哪些还指向当前文件（未改动），哪些已被旧数据占住（改动过）。
        var occupied = new List<FileTreeEntry>();
        var missing = new List<FileTreeEntry>();
        foreach (var file in files)
        {
            var sourcePath = Path.Combine(targetDirectory, file.RelativePath);
            var linkPath = Path.Combine(record.Root, file.RelativePath);
            if (!tree.FileExists(linkPath))
            {
                missing.Add(file);
                continue;
            }

            if (!links.IsHardLinkTo(linkPath, sourcePath))
            {
                occupied.Add(file);
            }
        }

        if (occupied.Count == 0 && missing.Count == 0)
        {
            return ProtectionRebuildOutcome.Skip("现有硬链接已与当前文件一一对应，无需重建", record.Root);
        }

        // 有冲突就必须换新目录：旧链接代表恢复前的数据，不能覆盖，也不能假装它还是当前数据。
        // 没有冲突时（比如只是新增了文件），补在原目录即可，不制造无谓的版本目录。
        string root;
        string? versionToken = null;
        IReadOnlyList<FileTreeEntry> toLink;
        if (occupied.Count > 0)
        {
            (root, versionToken) = NextRebuildRoot(record.Root);
            tree.EnsureDirectory(root);
            toLink = files;
        }
        else
        {
            root = record.Root;
            toLink = missing;
        }

        var issues = new List<string>();
        var linked = 0;
        var skipped = 0;
        var failed = 0;
        long totalBytes = 0;

        foreach (var file in toLink)
        {
            LinkOne(targetDirectory, root, file, ref linked, ref skipped, ref failed, ref totalBytes, issues);
        }

        if (linked + skipped == 0)
        {
            MarkStale(modId, root, "没有一个文件重建成功，保护维度记为失败");
            return new ProtectionRebuildOutcome(false, root, linked, skipped, failed, "没有一个文件重建成功", issues);
        }

        var now = clock.UtcNow;
        if (versionToken is not null)
        {
            var rebuilt = new ProtectionRecord(
                0,
                modId,
                "hard_link",
                root,
                record.RelativePath + versionToken,
                totalBytes,
                linked + skipped,
                null,
                null,
                failed > 0 ? "failed" : "unverified",
                failed > 0 ? now : null,
                failed > 0 ? $"{failed} 个文件未能建立硬链接" : null,
                now);
            var exists = protections
                .ExistsAsync(modId, "hard_link", rebuilt.RelativePath, CancellationToken.None)
                .GetAwaiter()
                .GetResult();
            if (!exists)
            {
                protections.AddAsync(rebuilt, CancellationToken.None).GetAwaiter().GetResult();
            }

            // 旧目录原样保留作历史副本，但登记上要写明它已不是当前内容，避免保护中心出现两条都像“在用”的记录。
            protections
                .UpdateVerifyAsync(
                    record.Id,
                    "superseded",
                    null,
                    $"旧目录保留作历史副本；当前内容见 {rebuilt.RelativePath}",
                    CancellationToken.None)
                .GetAwaiter()
                .GetResult();
        }

        // 部分失败不算"已保护"：保护维度单独记失败，恢复结论一个字都不改。
        if (failed > 0)
        {
            WriteProtectionState(modId, ProtectionState.Failed);
        }
        else
        {
            WriteProtectionState(modId, ProtectionState.ProtectedLink);
        }

        logger.Info("protection.rebuilt", "恢复后重建硬链接结束", new Dictionary<string, object?>
        {
            ["modId"] = modId,
            ["root"] = root,
            ["versioned"] = versionToken is not null,
            ["linked"] = linked,
            ["skipped"] = skipped,
            ["failed"] = failed,
        });

        return new ProtectionRebuildOutcome(true, root, linked, skipped, failed, null, issues);
    }

    private void LinkOne(
        string sourceDirectory,
        string root,
        FileTreeEntry file,
        ref int linked,
        ref int skipped,
        ref int failed,
        ref long totalBytes,
        List<string> issues)
    {
        var sourcePath = Path.Combine(sourceDirectory, file.RelativePath);
        var linkPath = Path.Combine(root, file.RelativePath);
        var linkDirectory = Path.GetDirectoryName(linkPath);
        if (!string.IsNullOrEmpty(linkDirectory))
        {
            tree.EnsureDirectory(linkDirectory);
        }

        if (tree.FileExists(linkPath))
        {
            if (links.IsHardLinkTo(linkPath, sourcePath))
            {
                skipped++;
                totalBytes += file.SizeBytes;
                return;
            }

            // 条件④：旧副本绝不覆盖。
            failed++;
            issues.Add($"保护路径已被占用且不是当前文件的链接，未覆盖：{file.RelativePath}");
            return;
        }

        var result = links.TryCreate(linkPath, sourcePath);
        if (!result.Created)
        {
            failed++;
            issues.Add($"建立硬链接失败（{result.ErrorCode}）：{file.RelativePath} {result.Message}");
            return;
        }

        if (!identity.IsSameFile(linkPath, sourcePath))
        {
            failed++;
            issues.Add($"建立后身份校验不一致，未计入保护：{file.RelativePath}");
            return;
        }

        linked++;
        totalBytes += file.SizeBytes;
    }

    /// <summary>时间戳版本目录；同秒重复执行就加序号，绝不落回已存在的目录。</summary>
    private (string Root, string Token) NextRebuildRoot(string oldRoot)
    {
        var trimmed = oldRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var baseRoot = trimmed
                       + RebuildMarker
                       + clock.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        var candidate = baseRoot;
        var index = 2;
        while (tree.DirectoryExists(candidate))
        {
            candidate = baseRoot + "-" + index.ToString(CultureInfo.InvariantCulture);
            index++;
        }

        return (candidate, candidate[trimmed.Length..]);
    }

    /// <summary>
    /// 恢复过程留下的留档/临时样本不属于模组内容，不纳入保护镜像：
    /// 它们要么是旧数据的第二份副本，要么是校验失败的证据，链接进来只会制造噪音。
    /// </summary>
    private static bool IsRestoreArtifact(string relativePath)
        => relativePath.Contains(".swg-bak-", StringComparison.OrdinalIgnoreCase)
           || relativePath.Contains(".swg-bad-", StringComparison.OrdinalIgnoreCase)
           || relativePath.EndsWith(".swg-restore.tmp", StringComparison.OrdinalIgnoreCase);

    private ProtectionRebuildOutcome MarkStale(long modId, string root, string reason)
    {
        WriteProtectionState(modId, ProtectionState.Failed);
        logger.Warn("protection.rebuild_skipped", reason, new Dictionary<string, object?>
        {
            ["modId"] = modId,
            ["root"] = root,
        });
        return ProtectionRebuildOutcome.Skip(reason, root);
    }

    /// <summary>只回写保护这一维；其它五维保持原值。</summary>
    private void WriteProtectionState(long modId, ProtectionState state)
    {
        var current = mods.GetStateAsync(modId, CancellationToken.None).GetAwaiter().GetResult();
        var next = new ModStateSnapshot(
            modId,
            current?.Subscription ?? SubscriptionState.Unknown,
            current?.Platform ?? PlatformState.Unknown,
            current?.File ?? FileState.Unknown,
            current?.Integrity ?? IntegrityState.Unknown,
            state,
            current?.UserManage ?? UserManageState.Tracked,
            clock.UtcNow);
        mods.SaveStateAsync(next, CancellationToken.None).GetAwaiter().GetResult();
    }
}
