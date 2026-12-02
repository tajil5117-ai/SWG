using System.Globalization;
using Swg.Domain.Model;

namespace Swg.Infrastructure.Steam;

/// <summary>单个 AppID 的读取结果。Issues 里是"读不到的原因"，必须原样进界面与日志。</summary>
public sealed record WorkshopReadResult(
    long AppId,
    IReadOnlyList<WorkshopItemSnapshot> Items,
    IReadOnlyList<string> Issues);

/// <summary>
/// 从本机 Steam 目录读取指定 AppID 的 Workshop 物品。
/// 只读：不写文件、不调用 Steam API、不访问网络。
/// 关键约束：内容目录存在只说明"有内容"，不代表已订阅；ACF 缺失或损坏一律记未知，不得当成未订阅。
/// </summary>
public sealed class SteamWorkshopReader
{
    public IReadOnlyList<SteamLibrary> ListLibraries(string steamRoot)
    {
        var libraries = new List<SteamLibrary>();
        var rootFull = Path.GetFullPath(steamRoot);

        libraries.Add(new SteamLibrary(rootFull, Array.Empty<long>()));

        var libraryFile = Path.Combine(rootFull, "steamapps", "libraryfolders.vdf");
        if (File.Exists(libraryFile))
        {
            libraries.AddRange(LibraryFoldersParser.ParseFile(libraryFile));
        }

        return libraries
            .DistinctBy(library => library.Path, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>
    /// 枚举本机所有"有工坊内容或工坊 ACF"的 AppID。
    /// 只认本地证据，不猜：某个库掉线就不可能在它上面发现 AppID，这是可接受的偏差，但要写进 issue。
    /// </summary>
    public IReadOnlyList<long> ListAppIds(string steamRoot)
    {
        var appIds = new SortedSet<long>();

        foreach (var library in ListLibraries(steamRoot))
        {
            var workshopRoot = Path.Combine(library.Path, "steamapps", "workshop");
            if (!Directory.Exists(workshopRoot))
            {
                continue;
            }

            foreach (var file in Directory.EnumerateFiles(workshopRoot, "appworkshop_*.acf"))
            {
                var name = Path.GetFileNameWithoutExtension(file);
                var digits = name["appworkshop_".Length..];
                if (long.TryParse(digits, NumberStyles.Integer, CultureInfo.InvariantCulture, out var appId))
                {
                    appIds.Add(appId);
                }
            }

            var contentRoot = Path.Combine(workshopRoot, "content");
            if (Directory.Exists(contentRoot))
            {
                foreach (var dir in Directory.EnumerateDirectories(contentRoot))
                {
                    if (long.TryParse(Path.GetFileName(dir), NumberStyles.Integer, CultureInfo.InvariantCulture, out var appId))
                    {
                        appIds.Add(appId);
                    }
                }
            }
        }

        return appIds.ToList();
    }

    public WorkshopReadResult ReadApp(string steamRoot, long appId)
    {
        var items = new List<WorkshopItemSnapshot>();
        var issues = new List<string>();

        foreach (var library in ListLibraries(steamRoot))
        {
            try
            {
                ReadLibrary(library, appId, items, issues);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or VdfParseException)
            {
                issues.Add($"库 {library.Path} 读取失败：{ex.Message}");
            }
        }

        return new WorkshopReadResult(appId, items, issues);
    }

    private static void ReadLibrary(SteamLibrary library, long appId, List<WorkshopItemSnapshot> items, List<string> issues)
    {
        var steamApps = Path.Combine(library.Path, "steamapps");
        var acfPath = Path.Combine(steamApps, "workshop", $"appworkshop_{appId.ToString(CultureInfo.InvariantCulture)}.acf");
        var contentRoot = Path.Combine(steamApps, "workshop", "content", appId.ToString(CultureInfo.InvariantCulture));

        // 外置库经常掉线。这是"库级"事实，由调用方（资料库扫描）统一报一次；
        // 在这里报会变成"每个 AppID 一条"，实测 11 个 App 就是 11 条噪音。
        if (!Directory.Exists(steamApps))
        {
            return;
        }

        var hasContent = Directory.Exists(contentRoot);

        AppWorkshopAcf? acf = null;
        if (!File.Exists(acfPath))
        {
            // 库里既没有内容也没有 ACF：它只是没装这个游戏，不算问题。
            if (hasContent)
            {
                issues.Add($"库 {library.Path} 有内容但缺少 appworkshop_{appId}.acf，订阅状态无法确认");
            }
        }
        else
        {
            try
            {
                acf = AppWorkshopAcfParser.ParseFile(acfPath);
            }
            catch (VdfParseException ex)
            {
                issues.Add($"库 {library.Path} 的 ACF 解析失败：{ex.Message}");
            }
        }

        var contentDirs = new Dictionary<long, string>();
        if (hasContent)
        {
            foreach (var dir in Directory.EnumerateDirectories(contentRoot))
            {
                var name = Path.GetFileName(dir);
                if (long.TryParse(name, NumberStyles.Integer, CultureInfo.InvariantCulture, out var workshopId))
                {
                    contentDirs[workshopId] = dir;
                }
            }
        }

        var allIds = new SortedSet<long>(contentDirs.Keys);
        if (acf is not null)
        {
            foreach (var id in acf.Items.Keys)
            {
                allIds.Add(id);
            }
        }

        foreach (var workshopId in allIds)
        {
            WorkshopItemEntry? entry = null;
            if (acf is not null)
            {
                acf.Items.TryGetValue(workshopId, out entry);
            }

            var hasDir = contentDirs.TryGetValue(workshopId, out var contentPath);

            var subscription = entry?.Subscription
                ?? SubscriptionEvidence.Unknown("ACF 无该物品记录，仅有内容目录，不能据此认定已订阅");

            InstallEvidence install;
            if (hasDir && entry is not null)
            {
                install = InstallEvidence.Installed("ACF 与内容目录都在");
            }
            else if (hasDir)
            {
                install = InstallEvidence.Installed("内容目录存在（ACF 无记录）");
            }
            else if (entry is not null)
            {
                install = InstallEvidence.Unknown("ACF 记录已安装，但内容目录不存在");
            }
            else
            {
                install = InstallEvidence.Unknown("既无内容目录也无 ACF 记录");
            }

            items.Add(new WorkshopItemSnapshot(
                appId,
                workshopId,
                library.Path,
                hasDir ? contentPath : null,
                hasDir ? Path.GetRelativePath(library.Path, contentPath!) : null,
                entry?.SizeBytes,
                entry?.TimeUpdated,
                subscription,
                install));
        }
    }
}
