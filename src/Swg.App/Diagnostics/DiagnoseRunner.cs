using System.Globalization;
using System.IO;
using System.Text.Json;
using Swg.Application.Abstractions;

namespace Swg.App.Diagnostics;

/// <summary>
/// 只读诊断：把"扫描到底看见了什么"原样倒出来，用于远程排查
/// "某个游戏一个模组都没识别出来"这类问题。
///
/// 它只回答四个事实，不做任何推断：
/// - 检测到的 Steam 根在哪、来源是什么；
/// - 每个库在不在线、库里有哪些 AppID 的内容目录 / ACF；
/// - 每个 AppID 各扫到几个模组、有哪些 issue；
/// - 本机装了哪些游戏。
/// </summary>
public sealed class DiagnoseRunner(IWorkshopSource source, ILibraryQuery? library = null)
{
    public int Run(string outputRoot)
    {
        try
        {
            return RunCore(outputRoot);
        }
        catch (Exception ex)
        {
            // 诊断命令是给用户跑的命令行，出错要能自己说清楚，不能弹窗。
            Console.WriteLine("diagnose failed: " + ex.GetType().Name + ": " + ex.Message);
            return 9;
        }
    }

    private int RunCore(string outputRoot)
    {
        // 控制台默认是 GBK，中文路径与来源会变问号，先切 UTF-8。
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        outputRoot = EnsureWritableOutput(outputRoot);

        var location = source.Locate();
        var report = new Dictionary<string, object?>();

        if (location is null)
        {
            report["ok"] = false;
            report["error"] = "未检测到 Steam 安装";
            Write(outputRoot, report);
            Console.WriteLine("diagnose: steam not found");
            return 8;
        }

        var libraries = source.ListLibraries(location.RootPath);
        var installed = source.ListInstalledGames(location.RootPath);
        var games = installed.ToDictionary(
            game => game.AppId,
            game => game.Name,
            EqualityComparer<long>.Default);

        var libraryRows = new List<object>();
        foreach (var library in libraries)
        {
            var online = source.IsLibraryOnline(library.Path);
            var workshop = Path.Combine(library.Path, "steamapps", "workshop");
            var contentRoot = Path.Combine(workshop, "content");
            var acfs = online && Directory.Exists(workshop)
                ? Directory.EnumerateFiles(workshop, "appworkshop_*.acf")
                    .Select(Path.GetFileName)
                    .OrderBy(name => name, StringComparer.Ordinal)
                    .ToList()
                : [];

            var contentApps = online && Directory.Exists(contentRoot)
                ? Directory.EnumerateDirectories(contentRoot)
                    .Select(Path.GetFileName)
                    .Where(name => long.TryParse(name, NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
                    .OrderBy(name => name, StringComparer.Ordinal)
                    .ToList()
                : [];

            libraryRows.Add(new
            {
                path = library.Path,
                online,
                acfCount = acfs.Count,
                acfApps = acfs,
                contentApps,
            });
        }

        var appIds = source.ListAppIds(location.RootPath);
        var appRows = new List<object>();
        var issues = new List<string>();
        var totalItems = 0;

        foreach (var appId in appIds)
        {
            var result = source.ReadApp(location.RootPath, appId);
            totalItems += result.Items.Count;
            foreach (var issue in result.Issues)
            {
                if (!issues.Contains(issue, StringComparer.Ordinal))
                {
                    issues.Add(issue);
                }
            }

            appRows.Add(new
            {
                appId,
                game = games.TryGetValue(appId, out var name) ? name : null,
                installed = games.ContainsKey(appId),
                items = result.Items.Count,
                issues = result.Issues,
            });
        }

        report["ok"] = true;
        report["steamRoot"] = location.RootPath;
        report["steamSource"] = location.Source;
        report["libraries"] = libraryRows;
        report["installedGameCount"] = installed.Count;
        report["appCount"] = appIds.Count;
        report["itemCount"] = totalItems;
        report["apps"] = appRows;
        report["issues"] = issues;

        // 磁盘上看得见不等于进了库：扫描可能中途死掉。把最近几次扫描的真实结果也倒出来，
        // 让“diagnose 一切正常、界面却缺游戏”这类情况有第二条线索可对。
        var lastScans = ReadLastScans();
        if (lastScans is not null)
        {
            report["lastScans"] = lastScans;
        }

        var path = Write(outputRoot, report);

        Console.WriteLine($"diagnose ok steam={location.RootPath} source={location.Source}");
        Console.WriteLine($"libraries={libraries.Count} apps={appIds.Count} items={totalItems} games={installed.Count}");
        if (lastScans is { Count: > 0 })
        {
            var latest = lastScans[0];
            Console.WriteLine(
                $"last scan {latest.Kind} {latest.Status} at {latest.StartedAt:yyyy-MM-dd HH:mm:ss}Z files={latest.FilesScanned} issues={latest.IssuesFound}"
                + (string.IsNullOrWhiteSpace(latest.Error) ? "" : " error=" + latest.Error));
        }
        foreach (var row in libraryRows.Cast<dynamic>())
        {
            Console.WriteLine($"  lib {row.path} online={row.online} acf={row.acfCount}");
        }

        foreach (var app in appRows.Cast<dynamic>())
        {
            var label = app.game is string g ? $" ({g})" : string.Empty;
            Console.WriteLine($"  app {app.appId}{label} items={app.items}");
        }

        foreach (var issue in issues)
        {
            Console.WriteLine("  issue " + issue);
        }

        Console.WriteLine("report " + path);
        return 0;
    }

    /// <summary>
    /// 报告要写到磁盘上。数据目录可能是只读的（装在 Program Files、被安全软件锁住、多人共用机器），
    /// 这种情况退回系统临时目录，别让"写不出报告"把诊断本身判死。
    /// </summary>
    private static string EnsureWritableOutput(string outputRoot)
    {
        try
        {
            Directory.CreateDirectory(outputRoot);
            return outputRoot;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            var fallback = Path.Combine(Path.GetTempPath(), "swg-diagnose");
            Directory.CreateDirectory(fallback);
            Console.WriteLine("warn: 数据目录写不进去（" + ex.GetType().Name + "），报告改写到 " + fallback);
            return fallback;
        }
    }

    /// <summary>读最近几次扫描记录；数据库没就绪时返回 null，不影响诊断本体。</summary>
    private IReadOnlyList<ScanSessionRow>? ReadLastScans()
    {
        if (library is null)
        {
            return null;
        }

        try
        {
            // 这里跑在命令行分支上，没有 UI 线程要保护，但仍放到线程池，避免同步等待异步实现。
            return Task.Run(() => library.ListScanSessionsAsync(5)).GetAwaiter().GetResult();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Console.WriteLine("last scan: 读不到扫描记录（" + ex.GetType().Name + "）");
            return null;
        }
    }

    private static string Write(string outputRoot, Dictionary<string, object?> report)
    {
        var json = JsonSerializer.Serialize(report, new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        });

        var path = Path.Combine(outputRoot, "diagnose.json");
        try
        {
            File.WriteAllText(path, json);
            return path;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 目录建得出来不代表写得进去（只读目录、被安全软件锁住的文件）。
            var fallback = Path.Combine(Path.GetTempPath(), "swg-diagnose");
            Directory.CreateDirectory(fallback);
            Console.WriteLine("warn: 报告写不进数据目录（" + ex.GetType().Name + "），改写到 " + fallback);
            return Write(fallback, report);
        }
    }
}
