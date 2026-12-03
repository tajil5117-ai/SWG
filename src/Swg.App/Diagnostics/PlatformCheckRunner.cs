using System.IO;
using System.Text.Json;
using Swg.Application.Probe;

namespace Swg.App.Diagnostics;

/// <summary>
/// 命令行平台检查：`SWG.exe --platform-check &lt;n&gt;`。
/// 只读公开页面，不建窗口、不改文件；结果写 &lt;dataRoot&gt;/probe/platform.json。
/// </summary>
public static class PlatformCheckRunner
{
    public static async Task<int> RunAsync(
        PlatformCheckService service,
        string dataRoot,
        int maxProbes,
        CancellationToken cancellationToken = default)
    {
        var summary = await service.RunAsync(maxProbes, cancellationToken).ConfigureAwait(false);
        var payload = new
        {
            candidates = summary.Candidates,
            probed = summary.Probed,
            skippedByInterval = summary.SkippedByInterval,
            delisted = summary.Delisted,
            suspected = summary.Suspected,
            available = summary.StillAvailable,
            unknown = summary.Unknown,
            issues = summary.Issues,
            durationMs = (int)summary.Duration.TotalMilliseconds,
        };

        var directory = Path.Combine(dataRoot, "probe");
        Directory.CreateDirectory(directory);
        File.WriteAllText(
            Path.Combine(directory, "platform.json"),
            JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true }));

        return summary.Issues.Count == 0 ? 0 : 8;
    }
}
