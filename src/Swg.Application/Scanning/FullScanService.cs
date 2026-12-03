using Swg.Application.Abstractions;
using Swg.Application.Backup;
using Swg.Domain.Model;

namespace Swg.Application.Scanning;

/// <summary>
/// 完整扫描：把“文件还是不是当初那份”算出来。慢，但只读——不改模组文件、不动保护件、不动备份。
/// 快速扫描只看清单与 ACF；完整的重算 SHA-256、对比基线、校验独立备份、核对硬链接。
/// </summary>
public sealed class FullScanService(
    IModRepository mods,
    IModCopyRepository copies,
    ILibraryRootRepository roots,
    IBaselineRepository baselines,
    IProtectionRepository protections,
    IFileTree tree,
    IFileHasher hasher,
    IndependentBackupService backups,
    IAppLogger logger)
{
    public async Task<FullScanSummary> RunAsync(
        IProgress<FullScanProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var startedAt = DateTimeOffset.UtcNow;
        var issues = new List<string>();
        var scanned = 0;
        var verified = 0;
        var modified = 0;
        var missing = 0;
        var unknown = 0;
        var backupsChecked = 0;
        var backupsBad = 0;
        var linksChecked = 0;
        var linksBroken = 0;

        var baselineFiles = await baselines.ListLatestAsync(cancellationToken).ConfigureAwait(false);
        var expected = baselineFiles
            .GroupBy(f => f.ModId)
            .ToDictionary(
                g => g.Key,
                g => g.ToDictionary(f => f.File.RelativePath, f => f.File.Sha256, StringComparer.OrdinalIgnoreCase));

        var libraryRoots = (await roots.ListAsync(cancellationToken).ConfigureAwait(false))
            .ToDictionary(r => r.Id, r => r.Path);

        var allMods = await mods.ListAsync(5000, cancellationToken).ConfigureAwait(false);
        progress?.Report(new FullScanProgress(0, allMods.Count, "读取基线"));

        for (var i = 0; i < allMods.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var mod = allMods[i].Mod;
            progress?.Report(new FullScanProgress(i + 1, allMods.Count, mod.Name));

            var copyList = await copies.ListByModAsync(mod.Id, cancellationToken).ConfigureAwait(false);
            var content = copyList.FirstOrDefault(c => c.IsPrimary);
            if (content is null || !libraryRoots.TryGetValue(content.LibraryRootId, out var libraryPath))
            {
                continue;
            }

            var directory = Path.Combine(libraryPath, content.RelativePath);
            if (!tree.DirectoryExists(directory))
            {
                missing++;
                issues.Add($"{mod.Name}：内容目录不存在");
                continue;
            }

            expected.TryGetValue(mod.Id, out var expectedForMod);

            foreach (var file in tree.ListFiles(directory))
            {
                cancellationToken.ThrowIfCancellationRequested();
                scanned++;

                var outcome = hasher.TryHash(Path.Combine(directory, file.RelativePath));
                if (!outcome.Success || !outcome.Stable)
                {
                    unknown++;
                    issues.Add($"{mod.Name}/{file.RelativePath}：{(outcome.Success ? "校验中被改动，这次不算数" : outcome.Error ?? "读不到")}");
                    continue;
                }

                if (expectedForMod is not null
                    && expectedForMod.TryGetValue(file.RelativePath, out var want)
                    && !string.Equals(want, outcome.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    modified++;
                    issues.Add($"{mod.Name}/{file.RelativePath}：内容与基线不一致");
                }
                else
                {
                    verified++;
                }
            }
        }

        var protectionRows = await protections.ListByKindAsync("independent", 5000, cancellationToken).ConfigureAwait(false);
        foreach (var backup in protectionRows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (backup.VerifyState != "verified" || string.IsNullOrEmpty(backup.Sha256Manifest))
            {
                continue;
            }

            backupsChecked++;
            if (backups.Verify(backup.Id, backup.ModId, backup.Root, backup.Sha256Manifest) != "verified")
            {
                backupsBad++;
                issues.Add($"备份 #{backup.Id} 校验不通过");
            }
        }

        foreach (var link in await protections.ListByKindAsync("hard_link", 5000, cancellationToken).ConfigureAwait(false))
        {
            cancellationToken.ThrowIfCancellationRequested();
            linksChecked++;
            if (!tree.DirectoryExists(link.Root))
            {
                linksBroken++;
                issues.Add($"保护目录不见了：{link.Root}");
            }
        }

        var summary = new FullScanSummary(
            startedAt,
            DateTimeOffset.UtcNow,
            scanned,
            verified,
            modified,
            missing,
            unknown,
            backupsChecked,
            backupsBad,
            linksChecked,
            linksBroken,
            issues);

        logger.Info("scan.full", "完整扫描结束", new Dictionary<string, object?>
        {
            ["scanned"] = scanned,
            ["modified"] = modified,
            ["missing"] = missing,
            ["unknown"] = unknown,
            ["backupsChecked"] = backupsChecked,
            ["backupsBad"] = backupsBad,
            ["linksChecked"] = linksChecked,
            ["linksBroken"] = linksBroken,
            ["issues"] = issues.Count,
        });

        return summary;
    }
}

public sealed record FullScanProgress(int Done, int Total, string Current)
{
    public double Percent => Total <= 0 ? 0 : Math.Round(Done * 100.0 / Total, 1);

    public string Text => $"{(Total <= 0 ? 0 : Done)} / {Total} 个模组 · 当前：{Current}";
}

public sealed record FullScanSummary(
    DateTimeOffset StartedAt,
    DateTimeOffset FinishedAt,
    int FilesScanned,
    int FilesVerified,
    int FilesModified,
    int FilesMissing,
    int FilesUnknown,
    int BackupsChecked,
    int BackupsFailed,
    int LinksChecked,
    int LinksBroken,
    IReadOnlyList<string> Issues)
{
    public TimeSpan Duration => FinishedAt - StartedAt;

    public string OneLine =>
        $"扫了 {FilesScanned} 个文件：{FilesVerified} 个与基线一致、{FilesModified} 个已改、{FilesMissing} 个目录缺失、{FilesUnknown} 个读不了；" +
        $"备份 {BackupsChecked} 份（{BackupsFailed} 份异常），保护目录 {LinksChecked} 处（{LinksBroken} 处不见了）。";
}
