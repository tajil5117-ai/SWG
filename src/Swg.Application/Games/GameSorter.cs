using Swg.Application.Abstractions;

namespace Swg.Application.Games;

/// <summary>游戏列表的排序方式。排序只影响看法，不影响任何数据。</summary>
public enum GameSort
{
    /// <summary>最近玩过（没玩过记录的排最后，按名称兜底）。</summary>
    LastPlayed = 0,

    /// <summary>累计游玩时长（无记录排最后）。</summary>
    Playtime = 1,

    /// <summary>占用空间。</summary>
    Size = 2,

    /// <summary>名称（不区分大小写的字典序）。</summary>
    Name = 3,

    /// <summary>工坊模组数。</summary>
    ModCount = 4,
}

/// <summary>
/// 纯排序逻辑，单独放一层以便测试。
/// 规则：拿不到数据的（null）永远排在后面，不参与"最大/最小"比较 ——
/// 否则"没玩过"会被当成"玩了 0 分钟"混进真实数据里。
/// </summary>
public static class GameSorter
{
    public static IReadOnlyList<GameRow> Sort(IEnumerable<GameRow> rows, GameSort sort)
    {
        var list = rows.ToList();
        switch (sort)
        {
            case GameSort.LastPlayed:
                return list
                    .OrderByDescending(row => row.LastPlayed.HasValue)
                    .ThenByDescending(row => row.LastPlayed ?? DateTimeOffset.MinValue)
                    .ThenBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase)
                    .ToList();

            case GameSort.Playtime:
                return list
                    .OrderByDescending(row => row.PlaytimeMinutes.HasValue)
                    .ThenByDescending(row => row.PlaytimeMinutes ?? 0)
                    .ThenBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase)
                    .ToList();

            case GameSort.Size:
                return list
                    .OrderByDescending(row => row.SizeBytes.HasValue)
                    .ThenByDescending(row => row.SizeBytes ?? 0)
                    .ThenBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase)
                    .ToList();

            case GameSort.ModCount:
                return list
                    .OrderByDescending(row => row.ModCount)
                    .ThenBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase)
                    .ToList();

            default:
                return list.OrderBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
    }
}
