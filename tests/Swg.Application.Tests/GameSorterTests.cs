using Swg.Application.Abstractions;
using Swg.Application.Games;

namespace Swg.Application.Tests;

public sealed class GameSorterTests
{
    private static GameRow Row(
        long appId,
        string name,
        long mods = 0,
        long? size = null,
        long? minutes = null,
        DateTimeOffset? lastPlayed = null)
        => new(appId, name, mods, 0, 0, 0, size, minutes, lastPlayed, null);

    [Fact]
    public void 按名称排序忽略大小写()
    {
        var rows = new[] { Row(1, "zeta"), Row(2, "Alpha"), Row(3, "beta") };

        var sorted = GameSorter.Sort(rows, GameSort.Name);

        Assert.Equal(new[] { "Alpha", "beta", "zeta" }, sorted.Select(r => r.Name));
    }

    [Fact]
    public void 按大小排序大的在前没数据的垫底()
    {
        var rows = new[] { Row(1, "a", size: 100), Row(2, "b", size: null), Row(3, "c", size: 900) };

        var sorted = GameSorter.Sort(rows, GameSort.Size);

        Assert.Equal(new long[] { 3, 1, 2 }, sorted.Select(r => r.AppId));
    }

    [Fact]
    public void 按游玩时长排序没玩过的不当成零分钟()
    {
        var rows = new[] { Row(1, "a", minutes: null), Row(2, "b", minutes: 30), Row(3, "c", minutes: 600) };

        var sorted = GameSorter.Sort(rows, GameSort.Playtime);

        Assert.Equal(new long[] { 3, 2, 1 }, sorted.Select(r => r.AppId));
    }

    [Fact]
    public void 按最近游玩排序时间新的在前()
    {
        var old = DateTimeOffset.Parse("2025-01-01T00:00:00Z", System.Globalization.CultureInfo.InvariantCulture);
        var recent = DateTimeOffset.Parse("2026-12-01T00:00:00Z", System.Globalization.CultureInfo.InvariantCulture);
        var rows = new[] { Row(1, "never", lastPlayed: null), Row(2, "old", lastPlayed: old), Row(3, "recent", lastPlayed: recent) };

        var sorted = GameSorter.Sort(rows, GameSort.LastPlayed);

        Assert.Equal(new long[] { 3, 2, 1 }, sorted.Select(r => r.AppId));
    }

    [Fact]
    public void 按模组数排序多的在前()
    {
        var rows = new[] { Row(1, "a", mods: 2), Row(2, "b", mods: 50), Row(3, "c", mods: 0) };

        var sorted = GameSorter.Sort(rows, GameSort.ModCount);

        Assert.Equal(new long[] { 2, 1, 3 }, sorted.Select(r => r.AppId));
    }
}
