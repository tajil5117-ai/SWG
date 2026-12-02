using System.Globalization;
using System.IO;
using System.Text.Json;
using Swg.Application.Abstractions;
using Swg.Domain.Model;
using Swg.Infrastructure.Steam;

namespace Swg.App.Diagnostics;

/// <summary>
/// 只读的 Steam 探测：找到安装位置 → 列出库 → 读指定 AppID 的 Workshop 物品 → 落一个 JSON 便于核对。
/// 不写 Steam 目录、不改数据库、不联网。
/// </summary>
public sealed class SteamProbeRunner
{
    private readonly IAppLogger _logger;

    public SteamProbeRunner(IAppLogger logger) => _logger = logger;

    /// <summary>返回 0 表示探测完成（哪怕结论是"未检测到 Steam"，那也是有效结论）。</summary>
    public int Run(long appId, string outputDirectory)
    {
        var installation = SteamInstallLocator.Locate();
        if (installation is null)
        {
            _logger.Warn("steam.probe", $"未检测到 Steam 安装，AppID {appId} 未探测");
            Write(outputDirectory, new
            {
                appId,
                found = false,
                reason = "未检测到 Steam 安装",
                items = Array.Empty<object>(),
                issues = Array.Empty<string>()
            });
            return 0;
        }

        var reader = new SteamWorkshopReader();
        var libraries = reader.ListLibraries(installation.RootPath);
        var result = reader.ReadApp(installation.RootPath, appId);

        var bySubscription = result.Items
            .GroupBy(item => item.Subscription.State)
            .ToDictionary(group => group.Key.ToString(), group => group.Count());

        _logger.Info("steam.probe", $"AppID {appId} 探测完成", new Dictionary<string, object?>
        {
            ["root"] = installation.RootPath,
            ["source"] = installation.Source,
            ["libraries"] = libraries.Count,
            ["items"] = result.Items.Count,
            ["issues"] = result.Issues.Count
        });

        Write(outputDirectory, new
        {
            appId,
            found = true,
            steamRoot = installation.RootPath,
            source = installation.Source,
            libraries = libraries.Select(library => new { path = library.Path, apps = library.AppIds.Count }),
            total = result.Items.Count,
            bySubscription,
            issues = result.Issues,
            items = result.Items.Select(item => new
            {
                workshopId = item.WorkshopId,
                libraryPath = item.LibraryPath,
                contentPath = item.ContentPath,
                sizeBytes = item.SizeBytes,
                timeUpdated = item.TimeUpdated?.ToString("O", CultureInfo.InvariantCulture),
                subscription = new { state = item.Subscription.State.ToString(), reason = item.Subscription.Reason },
                install = new { state = item.Install.State.ToString(), reason = item.Install.Reason }
            })
        });

        return 0;
    }

    private static void Write(string directory, object payload)
    {
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "steam-probe.json");
        File.WriteAllText(path, JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true }));
    }
}
