using System.IO;
using System.Text.Json;
using Swg.Application.Library;

namespace Swg.App.Diagnostics;

/// <summary>
/// 命令行资料库扫描：`SWG.exe --library-scan`。
/// 无窗口、可重复执行，结果写 &lt;dataRoot&gt;/probe/library-scan.json，供人核对"到底读到了什么"。
/// </summary>
public static class LibraryScanRunner
{
    public static async Task<(int Code, LibraryScanSummary Summary)> RunAsync(LibraryScanService service, string dataRoot, CancellationToken cancellationToken = default)
    {
        var summary = await service.ScanAsync(false, cancellationToken).ConfigureAwait(false);

        var directory = Path.Combine(dataRoot, "probe");
        Directory.CreateDirectory(directory);

        var payload = new
        {
            steamLocated = summary.SteamLocated,
            steamRoot = summary.SteamRoot,
            source = summary.SteamSource,
            apps = summary.AppCount,
            items = summary.ItemCount,
            created = summary.Created,
            updated = summary.Updated,
            issues = summary.Issues,
            durationMs = (long)summary.Duration.TotalMilliseconds,
        };

        var path = Path.Combine(directory, "library-scan.json");
        await File.WriteAllTextAsync(
            path,
            JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true }),
            cancellationToken).ConfigureAwait(false);

        return (summary.SteamLocated ? 0 : 1, summary);
    }
}
