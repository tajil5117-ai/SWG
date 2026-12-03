using Swg.Application.Abstractions;

namespace Swg.Application.Workshop;

public sealed record CatalogSyncSummary(
    int Requested,
    int Found,
    int NotFound,
    int Failed,
    int Batches,
    TimeSpan Duration,
    IReadOnlyList<string> Issues);

/// <summary>
/// 把工坊公开信息（标题/封面/可见性）拉进本地缓存，供界面显示。
/// 只影响展示：不写六维状态、不判下架——下架仍由《03》双重证据决定。
/// </summary>
public sealed class WorkshopCatalogSync(
    IWorkshopCatalogGateway gateway,
    IWorkshopCatalogRepository repository,
    IClock clock,
    IAppLogger logger,
    TimeSpan? maxAge = null,
    int batchSize = 100)
{
    private readonly TimeSpan _maxAge = maxAge ?? TimeSpan.FromDays(7);
    private readonly int _batchSize = Math.Clamp(batchSize, 1, 100);

    public async Task<CatalogSyncSummary> SyncAsync(long appId, int limit, CancellationToken cancellationToken = default)
    {
        var startedAt = clock.UtcNow;
        var issues = new List<string>();
        var stale = await repository.ListStaleAsync(_maxAge, startedAt, Math.Max(0, limit), cancellationToken).ConfigureAwait(false);
        if (stale.Count == 0)
        {
            return new CatalogSyncSummary(0, 0, 0, 0, 0, clock.UtcNow - startedAt, issues);
        }

        var found = 0;
        var notFound = 0;
        var failed = 0;
        var batches = 0;
        foreach (var chunk in stale.Chunk(_batchSize))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var result = await gateway.LookupAsync(chunk, cancellationToken).ConfigureAwait(false);
            batches++;
            await repository.UpsertManyAsync(appId, result.Entries, clock.UtcNow, cancellationToken).ConfigureAwait(false);

            foreach (var entry in result.Entries)
            {
                switch (entry.Outcome)
                {
                    case CatalogOutcome.Found:
                        found++;
                        break;
                    case CatalogOutcome.NotFound:
                        notFound++;
                        break;
                    default:
                        failed++;
                        logger.Warn("catalog.lookup", "工坊信息拉取失败", new Dictionary<string, object?>
                        {
                            ["workshopId"] = entry.WorkshopId,
                            ["outcome"] = entry.Outcome.ToString(),
                            ["detail"] = entry.Detail,
                        });
                        break;
                }
            }

            if (result.Error is { Length: > 0 } error)
            {
                issues.Add($"{string.Join(",", chunk.Take(3))} → {error}");
            }
        }

        logger.Info("catalog.sync", "工坊信息同步完成", new Dictionary<string, object?>
        {
            ["requested"] = stale.Count,
            ["found"] = found,
            ["notFound"] = notFound,
            ["failed"] = failed,
            ["batches"] = batches,
        });

        return new CatalogSyncSummary(stale.Count, found, notFound, failed, batches, clock.UtcNow - startedAt, issues);
    }
}
