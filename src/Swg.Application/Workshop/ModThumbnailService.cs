using System.Globalization;
using System.IO;
using Swg.Application.Abstractions;

namespace Swg.Application.Workshop;

public sealed record ThumbnailSummary(
    bool Enabled,
    int Attempted,
    int Downloaded,
    int Failed,
    IReadOnlyList<string> Issues)
{
    /// <summary>开关关着：什么都没做，界面照实说，不假装补过图。</summary>
    public static ThumbnailSummary Off { get; } = new(false, 0, 0, 0, []);
}

/// <summary>
/// 从工坊预览图地址把缺图模组的缩略图下载到本地缓存，再回写 mod.icon_path。
/// 只在设置里开了「从工坊补全缩略图」时动手；下载是只读操作，不改六维状态、不动保护副本。
/// 一张失败不影响其它张，失败原因如实记日志并在摘要里带出来。
/// </summary>
public sealed class ModThumbnailService(
    IMissingIconSource query,
    IModRepository mods,
    IUserSettings settings,
    IThumbnailDownloader downloader,
    IAppLogger logger,
    string iconRoot)
{
    public string IconRoot => iconRoot;

    public async Task<ThumbnailSummary> FillAsync(int limit = 200, CancellationToken cancellationToken = default)
    {
        var enabled = await settings
            .GetBoolAsync(SettingKeys.DownloadThumbnails, fallback: false, cancellationToken)
            .ConfigureAwait(false);
        if (!enabled)
        {
            return ThumbnailSummary.Off;
        }

        var candidates = await query
            .ListMissingIconAsync(Math.Clamp(limit, 1, 500), cancellationToken)
            .ConfigureAwait(false);
        if (candidates.Count == 0)
        {
            return new ThumbnailSummary(true, 0, 0, 0, []);
        }

        var downloaded = 0;
        var failed = 0;
        var issues = new List<string>();

        foreach (var row in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var directory = Path.Combine(
                iconRoot, row.AppId.ToString(CultureInfo.InvariantCulture));
            var path = Path.Combine(
                directory, row.WorkshopId.ToString(CultureInfo.InvariantCulture) + ".jpg");

            if (File.Exists(path) && new FileInfo(path).Length > 1024)
            {
                // 缓存已经在，只是上次没写回库里：直接补记录，不重复下载。
                await mods.UpdateIconPathAsync(row.ModId, path, cancellationToken).ConfigureAwait(false);
                downloaded++;
                continue;
            }

            var result = await downloader
                .DownloadAsync(row.PreviewUrl, path, cancellationToken)
                .ConfigureAwait(false);
            if (!result.Success)
            {
                failed++;
                issues.Add($"{row.WorkshopId} → {result.Error}");
                logger.Warn("thumbnail.download", "缩略图下载失败", new Dictionary<string, object?>
                {
                    ["workshopId"] = row.WorkshopId,
                    ["detail"] = result.Error,
                });
                continue;
            }

            await mods.UpdateIconPathAsync(row.ModId, path, cancellationToken).ConfigureAwait(false);
            downloaded++;
        }

        logger.Info("thumbnail.fill", "工坊缩略图补全完成", new Dictionary<string, object?>
        {
            ["attempted"] = candidates.Count,
            ["downloaded"] = downloaded,
            ["failed"] = failed,
        });

        return new ThumbnailSummary(true, candidates.Count, downloaded, failed, issues);
    }
}
