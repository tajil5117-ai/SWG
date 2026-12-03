using System.Globalization;
using System.IO;
using System.Text.Json;
using Swg.Application.Abstractions;
using Swg.Application.Backup;

namespace Swg.App.Diagnostics;

/// <summary>
/// 命令行独立备份：`SWG.exe --backup &lt;modId&gt;`，以及 `--backup-verify &lt;modId&gt;`。
/// 独立备份只在"用户明确要求"或"下架双重证据"时建立；本命令属于用户明确要求。
/// 结果写 &lt;dataRoot&gt;/probe/backup.json，失败原因如实记录。
/// </summary>
public static class BackupRunner
{
    public static async Task<int> RunAsync(
        IModRepository mods,
        IModCopyRepository copies,
        ILibraryRootRepository roots,
        IFileTree tree,
        IFileHasher hasher,
        IBaselineRepository baselines,
        IProtectionRepository protections,
        IndependentBackupService backups,
        string dataRoot,
        long modId,
        bool verifyOnly,
        CancellationToken cancellationToken = default)
    {
        var all = await mods.ListAsync(5000, cancellationToken).ConfigureAwait(false);
        var found = all.FirstOrDefault(item => item.Mod.Id == modId);
        if (found is null || found.Mod.AppId is not { } appId)
        {
            return Write(dataRoot, new { ok = false, error = "档案不存在或缺少 AppID", modId }, 2);
        }

        var entry = found;
        if (!long.TryParse(
                entry.Mod.WorkshopId,
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out var workshopId))
        {
            return Write(dataRoot, new { ok = false, error = "WorkshopID 不是数字，无法确定备份目录", modId }, 2);
        }

        var rootById = (await roots.ListAsync(cancellationToken).ConfigureAwait(false))
            .ToDictionary(root => root.Id, root => root.Path);
        string? source = null;
        foreach (var copy in await copies.ListByModAsync(modId, cancellationToken).ConfigureAwait(false))
        {
            if (!rootById.TryGetValue(copy.LibraryRootId, out var rootPath))
            {
                continue;
            }

            var candidate = Path.Combine(rootPath, copy.RelativePath);
            if (Directory.Exists(candidate))
            {
                source = candidate;
                break;
            }
        }

        if (source is null)
        {
            return Write(dataRoot, new { ok = false, error = "找不到可读的本地文件，独立备份不建立", modId }, 2);
        }

        if (verifyOnly)
        {
            var records = await protections.ListByModAsync(modId, cancellationToken).ConfigureAwait(false);
            var latest = records
                .Where(record => record.Kind == "independent")
                .OrderByDescending(record => record.Id)
                .FirstOrDefault();
            if (latest is null)
            {
                return Write(dataRoot, new { ok = false, error = "该模组没有独立备份记录", modId }, 2);
            }

            var state = backups.Verify(latest.Id, modId, latest.Root, latest.Sha256Manifest ?? string.Empty);
            return Write(
                dataRoot,
                new
                {
                    ok = state == "verified",
                    modId,
                    backupId = latest.Id,
                    root = latest.Root,
                    verifyState = state,
                },
                state == "verified" ? 0 : 4);
        }

        var files = tree.ListFiles(source);
        var baselineFiles = new List<BaselineFileEntry>(files.Count);
        foreach (var file in files)
        {
            var path = Path.Combine(source, file.RelativePath.Replace('/', Path.DirectorySeparatorChar));
            var hash = hasher.TryHash(path);
            if (!hash.Success || hash.Sha256 is null)
            {
                baselineFiles.Clear();
                break;
            }

            baselineFiles.Add(new BaselineFileEntry(file.RelativePath, hash.Sha256, hash.SizeBytes));
        }

        if (baselineFiles.Count > 0)
        {
            await baselines
                .CreateAsync(
                    $"mod-{modId.ToString(CultureInfo.InvariantCulture)}",
                    baselineFiles.Select(file => (modId, file)).ToList(),
                    "首次建立独立备份前记录的原始文件清单",
                    cancellationToken)
                .ConfigureAwait(false);
        }

        var summary = backups.Create(modId, appId, workshopId, source, dataRoot);
        return Write(
            dataRoot,
            new
            {
                ok = summary.Created,
                modId,
                appId,
                workshopId,
                source,
                root = summary.RootPath,
                files = summary.FileCount,
                totalBytes = summary.TotalBytes,
                manifest = summary.ManifestSha256,
                verifyState = summary.VerifyState,
                baselineFiles = baselineFiles.Count,
                issues = summary.Issues,
            },
            summary.Created ? 0 : 3);
    }

    private static int Write(string dataRoot, object payload, int code)
    {
        var directory = Path.Combine(dataRoot, "probe");
        Directory.CreateDirectory(directory);
        File.WriteAllText(
            Path.Combine(directory, "backup.json"),
            JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true }));
        return code;
    }
}
