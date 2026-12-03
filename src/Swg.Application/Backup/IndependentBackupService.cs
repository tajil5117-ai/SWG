using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Swg.Application.Abstractions;
using Swg.Domain.Model;

namespace Swg.Application.Backup;

public sealed record BackupSummary(
    bool Created,
    string? RootPath,
    int FileCount,
    long TotalBytes,
    string? ManifestSha256,
    string VerifyState,
    IReadOnlyList<string> Issues);

/// <summary>
/// 独立备份：把文件真正复制一份到数据目录，复制后逐个校验 SHA-256。
/// 与硬链接的本质区别：这里的文件是独立实体，原件被改/被删都不影响它。
/// 任何一步失败都不写 verified——宁可显示"校验失败"，也不显示"已备份"。
/// </summary>
public sealed class IndependentBackupService
{
    private readonly IFileTree _tree;
    private readonly IFileHasher _hasher;
    private readonly IFileCopyGateway _copier;
    private readonly IProtectionRepository _repository;
    private readonly IModRepository? _mods;
    private readonly IClock _clock;
    private readonly IAppLogger _logger;

    public IndependentBackupService(
        IFileTree tree,
        IFileHasher hasher,
        IFileCopyGateway copier,
        IProtectionRepository repository,
        IClock clock,
        IAppLogger logger,
        IModRepository? mods = null)
    {
        _tree = tree;
        _hasher = hasher;
        _copier = copier;
        _repository = repository;
        _mods = mods;
        _clock = clock;
        _logger = logger;
    }

    public BackupSummary Create(long modId, long appId, long workshopId, string sourceDirectory, string dataRoot)
    {
        var issues = new List<string>();
        if (!Directory.Exists(sourceDirectory))
        {
            issues.Add("原件目录不存在，未建立备份");
            return new BackupSummary(false, null, 0, 0, null, "failed", issues);
        }

        var stamp = _clock.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        var root = Path.Combine(
            dataRoot,
            "Backups",
            appId.ToString(CultureInfo.InvariantCulture),
            workshopId.ToString(CultureInfo.InvariantCulture),
            stamp);

        _tree.EnsureDirectory(root);

        var files = _tree.ListFiles(sourceDirectory);
        var manifest = new SortedDictionary<string, string>(StringComparer.Ordinal);
        long totalBytes = 0;
        var failed = false;

        foreach (var file in files)
        {
            var sourcePath = Path.Combine(sourceDirectory, file.RelativePath);
            var targetPath = Path.Combine(root, file.RelativePath);
            var targetDirectory = Path.GetDirectoryName(targetPath);
            if (targetDirectory is not null)
            {
                _tree.EnsureDirectory(targetDirectory);
            }

            var sourceHash = _hasher.TryHash(sourcePath);
            if (!sourceHash.Success || sourceHash.Sha256 is null)
            {
                failed = true;
                issues.Add($"原件读取失败（{sourceHash.Error}）：{file.RelativePath}");
                continue;
            }

            if (!sourceHash.Stable)
            {
                failed = true;
                issues.Add($"原件在读取过程中变化，未计入备份：{file.RelativePath}");
                continue;
            }

            if (!_copier.TryCopy(sourcePath, targetPath, out var copyError))
            {
                failed = true;
                issues.Add($"复制失败（{copyError}）：{file.RelativePath}");
                continue;
            }

            var copyHash = _hasher.TryHash(targetPath);
            if (!copyHash.Success || copyHash.Sha256 is null || !string.Equals(copyHash.Sha256, sourceHash.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                failed = true;
                issues.Add($"复制后校验不一致：{file.RelativePath}");
                continue;
            }

            manifest[file.RelativePath] = sourceHash.Sha256;
            totalBytes += sourceHash.SizeBytes;
        }

        var manifestPath = Path.Combine(root, "manifest.json");
        var manifestJson = JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(manifestPath, manifestJson, new UTF8Encoding(false));
        var manifestHash = HashFile(manifestPath);

        var verifyState = failed ? "failed" : "verified";
        var record = new ProtectionRecord(
            0,
            modId,
            "independent",
            root,
            stamp,
            totalBytes,
            manifest.Count,
            manifestHash,
            failed ? null : _clock.UtcNow,
            verifyState,
            failed ? _clock.UtcNow : null,
            failed ? "content_mismatch" : null,
            _clock.UtcNow);

        _repository.AddAsync(record, CancellationToken.None).GetAwaiter().GetResult();

        WriteProtectionState(modId, verifyState == "verified");
        _logger.Info("backup.created", "独立备份完成", new Dictionary<string, object?>
        {
            ["modId"] = modId,
            ["root"] = root,
            ["files"] = manifest.Count,
            ["verifyState"] = verifyState,
        });

        return new BackupSummary(true, root, manifest.Count, totalBytes, manifestHash, verifyState, issues);
    }

    /// <summary>备份只影响保护维度：已建过硬链接的不降级，未保护的记为 backup_only。</summary>
    private void WriteProtectionState(long modId, bool verified)
    {
        if (_mods is null)
        {
            return;
        }

        var current = _mods.GetStateAsync(modId, CancellationToken.None).GetAwaiter().GetResult();
        var protection = current?.Protection ?? ProtectionState.Unknown;
        var next = protection == ProtectionState.ProtectedLink
            ? ProtectionState.ProtectedLink
            : verified ? ProtectionState.BackupOnly : ProtectionState.Failed;
        var snapshot = new ModStateSnapshot(
            modId,
            current?.Subscription ?? SubscriptionState.Unknown,
            current?.Platform ?? PlatformState.Unknown,
            current?.File ?? FileState.Unknown,
            current?.Integrity ?? IntegrityState.Unknown,
            next,
            current?.UserManage ?? UserManageState.Tracked,
            _clock.UtcNow);
        _mods.SaveStateAsync(snapshot, CancellationToken.None).GetAwaiter().GetResult();
    }

    /// <summary>重新校验一份备份：逐个文件比对 manifest，结果如实落库。</summary>
    public string Verify(long backupId, long modId, string root, string manifestSha256)
    {
        var manifestPath = Path.Combine(root, "manifest.json");
        if (!File.Exists(manifestPath))
        {
            _repository.UpdateVerifyAsync(backupId, "failed", _clock.UtcNow, "file_missing", CancellationToken.None).GetAwaiter().GetResult();
            return "failed";
        }

        var currentManifestHash = HashFile(manifestPath);
        var manifest = JsonSerializer.Deserialize<SortedDictionary<string, string>>(File.ReadAllText(manifestPath))
                       ?? new SortedDictionary<string, string>(StringComparer.Ordinal);

        string? reason = null;
        foreach (var (relativePath, expected) in manifest)
        {
            var path = Path.Combine(root, relativePath);
            if (!File.Exists(path))
            {
                reason = "file_missing";
                break;
            }

            var hash = _hasher.TryHash(path);
            if (!hash.Success || hash.Sha256 is null)
            {
                reason = "read_error";
                break;
            }

            if (!string.Equals(hash.Sha256, expected, StringComparison.OrdinalIgnoreCase))
            {
                reason = "content_mismatch";
                break;
            }
        }

        if (reason is null && !string.Equals(currentManifestHash, manifestSha256, StringComparison.OrdinalIgnoreCase))
        {
            reason = "content_mismatch";
        }

        var state = reason is null ? "verified" : "failed";
        _repository.UpdateVerifyAsync(backupId, state, reason is null ? null : _clock.UtcNow, reason, CancellationToken.None)
            .GetAwaiter().GetResult();

        _logger.Info("backup.verified", "备份校验完成", new Dictionary<string, object?>
        {
            ["backupId"] = backupId,
            ["modId"] = modId,
            ["state"] = state,
            ["reason"] = reason,
        });

        return state;
    }

    private static string HashFile(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }
}
