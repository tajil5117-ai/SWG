using Swg.Infrastructure.Time;

namespace Swg.Infrastructure.Tests;

public sealed class SystemClockTests
{
    [Fact]
    public void 本地时间等于UTC换算后的本地时刻()
    {
        var clock = new SystemClock();

        var expected = TimeZoneInfo.ConvertTime(clock.UtcNow, TimeZoneInfo.Local);
        Assert.True((expected - clock.LocalNow).Duration() < TimeSpan.FromSeconds(1),
            $"本地时间偏差过大：{expected:O} vs {clock.LocalNow:O}");
    }

    [Fact]
    public void 连续读取不回退()
    {
        var clock = new SystemClock();

        var first = clock.UtcNow;
        var second = clock.UtcNow;

        Assert.True(second >= first);
    }
}
