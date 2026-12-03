using System.Globalization;
using System.IO;
using System.Text.Json;
using Swg.Application.Abstractions;
using Swg.Application.Protection;

namespace Swg.App.Diagnostics;

/// <summary>
/// 命令行保护：`SWG.exe --protect 3`。
/// 只挑"确实有本地文件"的模组，按体积从小到大处理，便于先用小模组验证。
/// 结果写 &lt;dataRoot&gt;/probe/protection.json，并如实记录失败原因。
/// </summary>
public static class ProtectionRunner
{
    public static async Task<int> RunAsync(
        IModRepository mods,
        IModCopyRepository copies,
        ILibraryRootRepository roots,
        ProtectionService protection,
        string dataRoot,
        int count,
        long? onlyModId = null,
        CancellationToken cancellationToken = default)
    {
        var results = new List<object>();
        var all = await mods.ListAsync(5000, cancellationToken).ConfigureAwait(false);
        var rootById = (await roots.ListAsync(cancellationToken).ConfigureAwait(false))
            .ToDictionary(root => root.Id, root => root.Path);

        var candidates = new List<(long ModId, long AppId, long WorkshopId, string Source, long Size)>();
        foreach (var entry in all)
        {
            if (onlyModId is { } wanted && entry.Mod.Id != wanted)
            {
                continue;
            }

            if (entry.Mod.AppId is not { } appId
                || !long.TryParse(entry.Mod.WorkshopId, NumberStyles.Integer, CultureInfo.InvariantCulture, out var workshopId))
            {
                continue;
            }

            var modCopies = await copies.ListByModAsync(entry.Mod.Id, cancellationToken).ConfigureAwait(false);
            foreach (var copy in modCopies)
            {
                if (!rootById.TryGetValue(copy.LibraryRootId, out var rootPath))
                {
                    continue;
                }

                var source = Path.Combine(rootPath, copy.RelativePath);
                if (Directory.Exists(source))
                {
                    candidates.Add((entry.Mod.Id, appId, workshopId, source, copy.SizeBytes));
                    break;
                }
            }
        }

        foreach (var candidate in candidates.OrderBy(c => c.Size).Take(Math.Max(0, count)))
        {
            var summary = protection.Protect(
                candidate.ModId,
                candidate.AppId,
                candidate.WorkshopId,
                candidate.Source,
                dataRoot);

            results.Add(new
            {
                modId = candidate.ModId,
                appId = candidate.AppId,
                workshopId = candidate.WorkshopId,
                source = candidate.Source,
                total = summary.Total,
                linked = summary.Linked,
                skipped = summary.Skipped,
                failed = summary.Failed,
                root = summary.RootPath,
                issues = summary.Issues,
            });
        }

        var directory = Path.Combine(dataRoot, "probe");
        Directory.CreateDirectory(directory);
        var payload = new { candidates = candidates.Count, processed = results.Count, results };
        await File.WriteAllTextAsync(
            Path.Combine(directory, "protection.json"),
            JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true }),
            cancellationToken).ConfigureAwait(false);

        return results.Count == 0 ? 1 : 0;
    }
}
