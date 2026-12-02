using System.Globalization;
using Swg.Desktop.Models;

namespace Swg.Desktop.Services;

/// <summary>离线模拟数据源。不读取 Steam、不触碰真实模组文件。</summary>
public static class MockData
{
    private static readonly string[] Games =
    {
        "Stellar Frontier", "Iron Meridian", "Ashen Vale"
    };

    private static readonly string[] ChineseNames =
    {
        "极光光影重制", "深海生态扩展", "古战场遗迹包", "工业时代载具", "霜原生存补丁",
        "玄武重甲套装", "夜色城市地图", "机械工坊核心", "丛林巨兽图鉴", "星轨导航协议",
        "废墟城邦复刻", "血色黎明武器包", "青空飞行器", "黑铁要塞扩建", "流沙商路"
    };

    private static readonly string[] EnglishNames =
    {
        "Sky UI Refined", "Realistic Water Two", "Enhanced Lighting Overhaul", "Ancient Ruins Pack",
        "Cargo Logistics Plus", "Better Combat Framework", "Northern Architecture Set", "Wildlife Expansion",
        "Steam Vent Recycling", "Advanced Power Grid", "Colony Manager Tools", "Vehicle Framework Core",
        "Faction Reputation Rework", "Terrain Scatter Library", "Weather System Rebuild"
    };

    private static readonly string[] Suffixes =
    {
        "Lite", "HD", "SE", "Patch", "Beta", "CN", "Fix", "Overhaul"
    };

    private static readonly string[] Authors =
    {
        "PixelForge", "北纬四十七", "IronHand", "灰烬工坊", "Nomad Studio", "零号档案",
        "VertexLab", "拾荒者", "Kettle & Co", "夜航船", "LumenWorks", "旧日回声"
    };

    private static readonly string[] Libraries =
    {
        "D:\\SteamLibrary\\steamapps\\workshop", "E:\\Games\\SteamLibrary\\steamapps\\workshop"
    };

    public static IReadOnlyList<ModEntry> BuildMods(int count = 5000, int seed = 20261202)
    {
        var rnd = new Random(seed);
        var list = new List<ModEntry>(count);

        for (var i = 0; i < count; i++)
        {
            var useChinese = rnd.Next(100) < 46;
            var baseName = useChinese
                ? ChineseNames[rnd.Next(ChineseNames.Length)]
                : EnglishNames[rnd.Next(EnglishNames.Length)];

            var name = rnd.Next(100) < 34
                ? $"{baseName} {Suffixes[rnd.Next(Suffixes.Length)]}"
                : baseName;

            if (rnd.Next(100) < 12) name += $" {rnd.Next(2, 9)}";

            var stateRoll = rnd.Next(1000);
            var state = stateRoll switch
            {
                < 812 => ModState.Protected,
                < 902 => ModState.Pending,
                < 962 => ModState.Modified,
                < 986 => ModState.Missing,
                _ => ModState.Conflict
            };

            var copies = state == ModState.Missing ? 1 : rnd.Next(100) < 18 ? rnd.Next(2, 4) : 1;
            var copyList = new List<ModCopy>(copies);

            for (var c = 0; c < copies; c++)
            {
                var lib = Libraries[rnd.Next(Libraries.Length)];
                var sizeMb = Math.Round(rnd.NextDouble() * 640 + 1.2, 1);
                copyList.Add(new ModCopy
                {
                    Library = c == 0 ? lib : Libraries[(Array.IndexOf(Libraries, lib) + c) % Libraries.Length],
                    Path = $"{lib}\\content\\{700000000 + rnd.Next(0, 999999999)}\\",
                    Size = sizeMb >= 1024
                        ? $"{Math.Round(sizeMb / 1024, 2).ToString(CultureInfo.InvariantCulture)} GB"
                        : $"{sizeMb.ToString("0.0", CultureInfo.InvariantCulture)} MB",
                    Hash = $"{(uint)rnd.Next() ^ (uint)rnd.Next():x8}...{Guid.NewGuid().ToString("N")[..6]}",
                    State = c == 0 ? "主副本" : "镜像副本",
                    IsPrimary = c == 0
                });
            }

            var daysAgo = rnd.Next(0, 420);
            var updated = DateTime.Today.AddDays(-daysAgo);

            list.Add(new ModEntry
            {
                Name = name,
                WorkshopId = (3000000000L + rnd.Next(0, 99999999)).ToString(CultureInfo.InvariantCulture),
                Author = Authors[rnd.Next(Authors.Length)],
                Game = Games[rnd.Next(Games.Length)],
                Size = copyList[0].Size,
                Updated = updated.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                State = state,
                CopyCount = copies,
                IssueCount = state is ModState.Conflict or ModState.Missing ? rnd.Next(1, 3) : 0,
                IsTracked = rnd.Next(100) < 94,
                Copies = copyList
            });
        }

        return list;
    }

    public static IReadOnlyList<ScanIssue> BuildIssues() => new List<ScanIssue>
    {
        new()
        {
            Severity = IssueSeverity.Critical, Title = "模组目录哈希与基线不一致",
            Detail = "检测到 42 个文件被替换，基线记录于 2026-11-18，最近一次改动来自外部进程。",
            Target = "极光光影重制 SE", Time = "10:42:18"
        },
        new()
        {
            Severity = IssueSeverity.High, Title = "创意工坊订阅已失效，但本地仍保留副本",
            Detail = "Workshop ID 3128874611 在 Steam 端已取消订阅，本地 1.8 GB 文件仍占用保护目录。",
            Target = "Ancient Ruins Pack", Time = "10:42:31"
        },
        new()
        {
            Severity = IssueSeverity.High, Title = "同一模组存在两份不同哈希的副本",
            Detail = "D 盘副本与 E 盘镜像内容不一致，可能为手动拷贝导致，需要指定主副本。",
            Target = "Enhanced Lighting Overhaul", Time = "10:42:55"
        },
        new()
        {
            Severity = IssueSeverity.Medium, Title = "模组目录缺少 manifest 基线",
            Detail = "该模组从未被完整扫描过，保护状态仅在文件级别成立，无法做完整性还原。",
            Target = "青空飞行器", Time = "10:43:07"
        },
        new()
        {
            Severity = IssueSeverity.Medium, Title = "文件时间戳异常（未来时间）",
            Detail = "3 个文件的 LastWriteTime 为 2027-04-09，可能导致增量扫描误判为已修改。",
            Target = "工业时代载具", Time = "10:43:19"
        },
        new()
        {
            Severity = IssueSeverity.Medium, Title = "模组体积超出保护配额",
            Detail = "单模组 2.4 GB，超过设置中 2 GB 的软限制，后续增量备份可能被跳过。",
            Target = "废墟城邦复刻", Time = "10:43:26"
        },
        new()
        {
            Severity = IssueSeverity.Low, Title = "存在空目录残留",
            Detail = "Subscribed 目录下 7 个空文件夹，通常是卸载后未清理，可安全归档。",
            Target = "（多个模组）", Time = "10:43:40"
        },
        new()
        {
            Severity = IssueSeverity.Low, Title = "模组描述包含无效链接",
            Detail = "解析 description 时发现 2 个失效的 steamcommunity 链接，不影响运行。",
            Target = "星轨导航协议", Time = "10:43:52"
        }
    };

    public static IReadOnlyList<ActivityItem> BuildActivities() => new List<ActivityItem>
    {
        new() { Kind = ActivityKind.Scan, Title = "完成全量扫描", Detail = "4,982 个模组 / 18,431 份副本，用时 2 分 41 秒", Time = "10:44" },
        new() { Kind = ActivityKind.Protect, Title = "新增保护 36 个模组", Detail = "基线哈希写入资料库 v2026.12.02-01", Time = "10:31" },
        new() { Kind = ActivityKind.Modify, Title = "检测到外部改动", Detail = "极光光影重制 SE：42 个文件被替换", Time = "10:42" },
        new() { Kind = ActivityKind.Restore, Title = "恢复 3 个模组到基线", Detail = "从镜像副本还原，校验通过", Time = "09:58" },
        new() { Kind = ActivityKind.Scan, Title = "增量扫描（3 个库）", Detail = "发现 1 个新订阅、2 个目录缺失", Time = "09:12" },
        new() { Kind = ActivityKind.Protect, Title = "资料库快照归档", Detail = "snapshot-2026-12-01.snap，142 MB", Time = "昨天 23:40" }
    };
}
