using System.IO;
using System.Text.Json;
using Swg.Application.Abstractions;
using Swg.Application.Workshop;

namespace Swg.App.Diagnostics;

/// <summary>`--catalog-sync [n]`：只查工坊公开信息并落缓存，不建窗口、不改六维状态。</summary>
public sealed class CatalogRunner(WorkshopCatalogSync sync, IAppLogger logger)
{
    public int Run(long appId, int limit, string dataRoot)
    {
        var directory = Path.Combine(dataRoot, "probe");
        try
        {
            Directory.CreateDirectory(directory);
            var summary = sync.SyncAsync(appId, limit, CancellationToken.None).GetAwaiter().GetResult();
            var payload = new
            {
                ok = summary.Failed == 0,
                appId,
                requested = summary.Requested,
                found = summary.Found,
                notFound = summary.NotFound,
                failed = summary.Failed,
                batches = summary.Batches,
                durationMs = (long)summary.Duration.TotalMilliseconds,
                issues = summary.Issues,
            };
            File.WriteAllText(
                Path.Combine(directory, "catalog.json"),
                JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true }));
            return summary.Failed == 0 ? 0 : 7;
        }
        catch (Exception exception)
        {
            logger.Error("catalog.sync", "工坊信息同步异常", exception);
            return 7;
        }
    }
}
