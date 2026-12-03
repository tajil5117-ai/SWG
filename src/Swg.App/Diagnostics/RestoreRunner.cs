using System.Globalization;
using System.IO;
using System.Text.Json;
using Swg.Application.Abstractions;
using Swg.Application.Restore;

namespace Swg.App.Diagnostics;

/// <summary>命令行恢复：`--restore-plan &lt;modId&gt;` 生成计划，`--restore &lt;planId&gt;` 执行。</summary>
public static class RestoreRunner
{
    public static int RunPlan(RestoreService service, IModRepository mods, long modId, string dataRoot)
    {
        var mod = mods.ListAsync(5000, CancellationToken.None).GetAwaiter().GetResult()
            .FirstOrDefault(entry => entry.Mod.Id == modId);

        if (mod?.Mod.AppId is not { } appId
            || !long.TryParse(mod.Mod.WorkshopId, NumberStyles.Integer, CultureInfo.InvariantCulture, out var workshopId))
        {
            Write(dataRoot, "restore-plan.json", new { ok = false, reason = "档案缺少 AppID/WorkshopID" });
            return 5;
        }

        var summary = service.BuildPlan(modId, appId, workshopId);
        Write(dataRoot, "restore-plan.json", new
        {
            ok = summary.Planned,
            reason = summary.Reason,
            planId = summary.PlanId,
            files = summary.FileCount,
            bytes = summary.TotalBytes,
            backupRoot = summary.BackupRoot,
            target = summary.TargetDirectory,
        });
        return summary.Planned ? 0 : 3;
    }

    public static int Run(long planId, RestoreService service, string dataRoot)
    {
        var outcome = service.Execute(planId);
        Write(dataRoot, "restore.json", new
        {
            status = outcome.Status,
            restored = outcome.Restored,
            failed = outcome.Failed,
            issues = outcome.Issues,
            protection = outcome.Protection is { } protection
                ? new
                {
                    rebuilt = protection.Rebuilt,
                    root = protection.RootPath,
                    linked = protection.Linked,
                    skipped = protection.Skipped,
                    failed = protection.Failed,
                    reason = protection.Reason,
                    issues = protection.Issues,
                }
                : null,
        });
        return outcome.Status == "succeeded" ? 0 : 4;
    }

    private static void Write(string dataRoot, string name, object payload)
    {
        var directory = Path.Combine(dataRoot, "probe");
        Directory.CreateDirectory(directory);
        File.WriteAllText(
            Path.Combine(directory, name),
            JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true }));
    }
}
