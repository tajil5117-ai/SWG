using Swg.Domain.Model;
using Swg.Infrastructure.Steam;
using Xunit;

namespace Swg.Infrastructure.Tests;

public sealed class AppWorkshopAcfTests
{
    private const string SampleAcf = """
        "AppWorkshop"
        {
            "appid"		"730"
            "SizeOnDisk"		"1048576"
            "NeedsUpdate"		"0"
            "WorkshopItemsInstalledCount"		"3"
            "WorkshopItemDetails"
            {
                "111111111"
                {
                    "manifest"		"1234567890"
                    "size"		"2048"
                    "timeupdated"		"1700000000"
                    "subscribedby"		"{\"76561197960287930\":\"1700000000\"}"
                }
                "222222222"
                {
                    "manifest"		"999"
                    "size"		"4096"
                    "timeupdated"		"1700000100"
                    "subscribedby"		"{}"
                }
                "333333333"
                {
                    "manifest"		"777"
                    "size"		"512"
                    "subscribedby"		"not-a-json"
                }
            }
            "WorkshopItemsInstalled"
            {
                "111111111" { "size" "2048" "timeupdated" "1700000000" "manifest" "1234567890" }
                "222222222" { "size" "4096" "timeupdated" "1700000100" "manifest" "999" }
                "444444444" { "size" "128" "timeupdated" "1700000200" "manifest" "555" }
            }
        }
        """;

    [Fact]
    public void 读取AppId与物品数量()
    {
        var acf = AppWorkshopAcfParser.Parse(SampleAcf);

        Assert.Equal(730, acf.AppId);
        Assert.Equal(3, acf.InstalledCount);
        Assert.Equal(4, acf.Items.Count);
    }

    [Fact]
    public void subscribedby有订阅者即视为已订阅()
    {
        var item = AppWorkshopAcfParser.Parse(SampleAcf).Items[111111111];

        Assert.Equal(EvidenceState.Positive, item.Subscription.State);
        Assert.Equal(2048, item.SizeBytes);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1700000000), item.TimeUpdated);
        Assert.Equal("1234567890", item.Manifest);
    }

    [Fact]
    public void subscribedby空集合视为未订阅()
    {
        var item = AppWorkshopAcfParser.Parse(SampleAcf).Items[222222222];

        Assert.Equal(EvidenceState.Negative, item.Subscription.State);
    }

    [Fact]
    public void subscribedby格式异常一律未知()
    {
        var item = AppWorkshopAcfParser.Parse(SampleAcf).Items[333333333];

        Assert.Equal(EvidenceState.Unknown, item.Subscription.State);
        Assert.Contains("无法识别", item.Subscription.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void 只有安装记录时订阅状态未知()
    {
        var item = AppWorkshopAcfParser.Parse(SampleAcf).Items[444444444];

        Assert.Equal(EvidenceState.Unknown, item.Subscription.State);
        Assert.Contains("订阅状态未知", item.Subscription.Reason, StringComparison.Ordinal);
        Assert.Equal(128, item.SizeBytes);
    }

    [Fact]
    public void 缺少subscribedby字段时未知()
    {
        const string text = """
            "AppWorkshop"
            {
                "appid" "730"
                "WorkshopItemDetails"
                {
                    "555" { "size" "1" "timeupdated" "1700000000" "manifest" "1" }
                }
            }
            """;

        var item = AppWorkshopAcfParser.Parse(text).Items[555];

        Assert.Equal(EvidenceState.Unknown, item.Subscription.State);
        Assert.Contains("subscribedby", item.Subscription.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void 损坏的ACF抛解析异常而不是当成未订阅()
    {
        const string broken = """
            "AppWorkshop" { "appid" "730" "WorkshopItemDetails" { "1" { "size" "1"
            """;

        Assert.Throws<VdfParseException>(() => AppWorkshopAcfParser.Parse(broken));
    }

    [Fact]
    public void 非数字键被忽略()
    {
        const string text = """
            "AppWorkshop"
            {
                "appid" "730"
                "WorkshopItemDetails"
                {
                    "not-an-id" { "subscribedby" "{}" }
                    "42" { "subscribedby" "{\"1\":\"1\"}" }
                }
            }
            """;

        var acf = AppWorkshopAcfParser.Parse(text);

        Assert.Single(acf.Items);
        Assert.True(acf.Items.ContainsKey(42));
    }

    [Fact]
    public void 裸账号ID形式的subscribedby也算已订阅()
    {
        // 2026-12 真机 ACF（E:\Steam）实测格式：客户端直接把账号 ID 写成裸值
        const string text = """
            "AppWorkshop"
            {
                "appid" "1623730"
                "WorkshopItemDetails"
                {
                    "3625223587" { "manifest" "5708665475398075558" "subscribedby" "1622802612" }
                }
            }
            """;

        var item = AppWorkshopAcfParser.Parse(text).Items[3625223587];

        Assert.Equal(EvidenceState.Positive, item.Subscription.State);
        Assert.Contains("账号 ID", item.Subscription.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void subscribedby为零时保持未知()
    {
        const string text = """
            "AppWorkshop"
            {
                "appid" "730"
                "WorkshopItemDetails"
                {
                    "42" { "subscribedby" "0" }
                }
            }
            """;

        var item = AppWorkshopAcfParser.Parse(text).Items[42];

        Assert.Equal(EvidenceState.Unknown, item.Subscription.State);
    }
}
