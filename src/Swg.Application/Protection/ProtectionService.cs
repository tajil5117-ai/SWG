using System.IO;
using System.Globalization;
using Swg.Application.Abstractions;
using Swg.Domain.Model;

namespace Swg.Application.Protection;

public sealed record ProtectionSummary(
    long ModId,
    int Total,
    int Linked,
    int Skipped,
    int Failed,
    string? RootPath,
    IReadOnlyList<string> Issues);

/// <summary>
/// L1 预授权自动保护：可靠确认订阅 + 本地文件存在 + 当前无有效保护 时，为每个文件建硬链接。
/// 三条硬约束：不覆盖已存在的路径、不改动原件、任何一步失败都如实记录不假装成功。
/// </summary>
public sealed class ProtectionService
{
    private readonly IFileIdentityProbe _identity;
    private readonly IHardLinkGateway _links;
    private readonly IFileTree _tree;
    private readonly IProtectionRepository _repository;
    private readonly IModRepository? _mods;
    private readonly IClock _clock;
    /// <summary>只回写保护这一维；订阅/文件/完整性/平台/用户管理保持原值。</summary>
    private void WriteProtectionState(long modId, ProtectionState state)
    {
        if (_mods is null)
        {
            return;
        }

        var current = _mods.GetStateAsync(modId, CancellationToken.None).GetAwaiter().GetResult();
        var next = new ModStateSnapshot(
            modId,
            current?.Subscription ?? SubscriptionState.Unknown,
            current?.Platform ?? PlatformState.Unknown,
            current?.File ?? FileState.Unknown,
            current?.Integrity ?? IntegrityState.Unknown,
            state,
            current?.UserManage ?? UserManageState.Tracked,
            _clock.UtcNow);
        _mods.SaveStateAsync(next, CancellationToken.None).GetAwaiter().GetResult();
    }

    private readonly IAppLogger _logger;

    public ProtectionService(
        IFileIdentityProbe identity,
        IHardLinkGateway links,
        IFileTree tree,
        IProtectionRepository repository,
        IClock clock,
        IAppLogger logger,
        IModRepository? mods = null)
    {
        _identity = identity;
        _links = links;
        _tree = tree;
        _repository = repository;
        _mods = mods;
        _clock = clock;
        _logger = logger;
    }

    public ProtectionSummary Protect(
        long modId,
        long appId,
        long workshopId,
        string sourceDirectory,
        string? dataRoot = null)
    {
        var issues = new List<string>();

        if (!Directory.Exists(sourceDirectory))
        {
            issues.Add("原件目录不存在，未建立保护");
            _logger.Warn("protection.skipped", "原件目录不存在", new Dictionary<string, object?>
            {
                ["modId"] = modId,
                ["source"] = sourceDirectory,
            });
            return new ProtectionSummary(modId, 0, 0, 0, 0, null, issues);
        }

        var volumeRoot = _identity.GetVolumeRoot(sourceDirectory);
        var candidates = ProtectionRootResolver.ResolveCandidates(volumeRoot, dataRoot, appId, workshopId);
        var root = _tree.EnsureFirstWritable(candidates, out var writeError);
        if (root is null)
        {
            issues.Add($"无法确定可写的保护目录，未建立保护：{writeError ?? "无候选目录"}");
            _logger.Warn("protection.skipped", "无法确定保护目录", new Dictionary<string, object?>
            {
                ["modId"] = modId,
                ["volumeRoot"] = volumeRoot,
                ["candidates"] = string.Join(" | ", candidates),
                ["error"] = writeError,
            });
            return new ProtectionSummary(modId, 0, 0, 0, 0, null, issues);
        }

        var files = _tree.ListFiles(sourceDirectory);
        if (files.Count == 0)
        {
            issues.Add("原件目录为空，未建立保护");
            return new ProtectionSummary(modId, 0, 0, 0, 0, root, issues);
        }

        var linked = 0;
        var skipped = 0;
        var failed = 0;
        long totalBytes = 0;

        foreach (var file in files)
        {
            var sourcePath = Path.Combine(sourceDirectory, file.RelativePath);
            var linkPath = Path.Combine(root, file.RelativePath);
            var linkDirectory = Path.GetDirectoryName(linkPath);

            if (linkDirectory is not null)
            {
                _tree.EnsureDirectory(linkDirectory);
            }

            if (File.Exists(linkPath))
            {
                if (_links.IsHardLinkTo(linkPath, sourcePath))
                {
                    // 已经是有效的硬链接：跳过，不重复建。
                    skipped++;
                    totalBytes += file.SizeBytes;
                    continue;
                }

                // 路径被占且不是我们的链接：绝不覆盖。
                failed++;
                issues.Add($"保护路径已被占用且不是原件链接，未覆盖：{file.RelativePath}");
                continue;
            }

            var result = _links.TryCreate(linkPath, sourcePath);
            if (!result.Created)
            {
                failed++;
                issues.Add($"建立硬链接失败（{result.ErrorCode}）：{file.RelativePath} {result.Message}");
                continue;
            }

            if (!_identity.IsSameFile(linkPath, sourcePath))
            {
                failed++;
                issues.Add($"建立后身份校验不一致，未计入保护：{file.RelativePath}");
                continue;
            }

            linked++;
            totalBytes += file.SizeBytes;
        }

        var now = _clock.UtcNow;
        var record = new ProtectionRecord(
            0,
            modId,
            "hard_link",
            root,
            $"{appId.ToString(CultureInfo.InvariantCulture)}/{workshopId.ToString(CultureInfo.InvariantCulture)}",
            totalBytes,
            linked + skipped,
            null,
            null,
            "unverified",
            null,
            null,
            now);

        // 同一模组同一保护位置只保留一条硬链接记录；重复运行不制造历史噪音（历史版本只用于独立备份）。
        var exists = _repository
            .ExistsAsync(modId, "hard_link", record.RelativePath, CancellationToken.None)
            .GetAwaiter()
            .GetResult();
        if (!exists)
        {
            _repository.AddAsync(record, CancellationToken.None).GetAwaiter().GetResult();
        }
        // 已建的部分（linked）加上"原本就已建好的"（skipped）都算受保护；一个都没成才是失败。
        if (linked + skipped + failed > 0)
        {
            var protectedNow = linked > 0 || (skipped > 0 && failed == 0);
            WriteProtectionState(modId, protectedNow ? ProtectionState.ProtectedLink : ProtectionState.Failed);
        }

        _logger.Info("protection.linked", "硬链接保护完成", new Dictionary<string, object?>
        {
            ["modId"] = modId,
            ["root"] = root,
            ["linked"] = linked,
            ["skipped"] = skipped,
            ["failed"] = failed,
        });

        return new ProtectionSummary(modId, files.Count, linked, skipped, failed, root, issues);
    }
}
