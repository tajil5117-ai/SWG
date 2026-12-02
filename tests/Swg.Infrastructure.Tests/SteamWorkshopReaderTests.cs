using Swg.Domain.Model;
using Swg.Infrastructure.Steam;
using Xunit;

namespace Swg.Infrastructure.Tests;

public sealed class SteamWorkshopReaderTests
{
    private const string Acf = """
        "AppWorkshop"
        {
            "appid"		"730"
            "WorkshopItemsInstalledCount"		"3"
            "WorkshopItemDetails"
            {
                "111" { "size" "2048" "timeupdated" "1700000000" "subscribedby" "{\"76561197960287930\":\"1700000000\"}" }
                "222" { "size" "4096" "timeupdated" "1700000100" "subscribedby" "{}" }
                "333" { "size" "512" "timeupdated" "1700000200" "subscribedby" "{\"76561197960287930\":\"1700000200\"}" }
            }
            "WorkshopItemsInstalled"
            {
                "111" { "size" "2048" "timeupdated" "1700000000" }
                "222" { "size" "4096" "timeupdated" "1700000100" }
                "333" { "size" "512" "timeupdated" "1700000200" }
            }
        }
        """;

    private static string BuildSteamTree(out string secondaryLibrary)
    {
        var root = TestPaths.NewDirectory("steam");
        var steamApps = Path.Combine(root, "steamapps");
        Directory.CreateDirectory(Path.Combine(steamApps, "workshop"));

        secondaryLibrary = TestPaths.NewDirectory("steam-lib2");
        Directory.CreateDirectory(Path.Combine(secondaryLibrary, "steamapps", "workshop"));

        File.WriteAllText(
            Path.Combine(steamApps, "libraryfolders.vdf"),
            $$"""
             "libraryfolders"
             {
                 "0" { "path" "{{Escape(root)}}" }
                 "1" { "path" "{{Escape(secondaryLibrary)}}" }
             }
             """);

        File.WriteAllText(Path.Combine(steamApps, "workshop", "appworkshop_730.acf"), Acf);

        // 111 有目录（正例），222 有目录（已取消订阅但内容还在），333 无目录（记录存在但文件不见）
        Directory.CreateDirectory(Path.Combine(steamApps, "workshop", "content", "730", "111"));
        Directory.CreateDirectory(Path.Combine(steamApps, "workshop", "content", "730", "222"));
        // 444 只有目录、ACF 完全没有记录
        Directory.CreateDirectory(Path.Combine(steamApps, "workshop", "content", "730", "444"));

        Directory.CreateDirectory(Path.Combine(secondaryLibrary, "steamapps", "workshop", "content", "730", "999"));
        File.WriteAllText(
            Path.Combine(secondaryLibrary, "steamapps", "workshop", "appworkshop_730.acf"),
            """
            "AppWorkshop"
            {
                "appid" "730"
                "WorkshopItemDetails"
                {
                    "999" { "size" "10" "subscribedby" "{\"1\":\"1\"}" }
                }
            }
            """);

        return root;
    }

    private static string Escape(string path) => path.Replace("\\", "\\\\", StringComparison.Ordinal);

    [Fact]
    public void 读取主库与副库的物品()
    {
        var root = BuildSteamTree(out _);
        var result = new SteamWorkshopReader().ReadApp(root, 730);

        Assert.Equal(730, result.AppId);
        Assert.Equal(new long[] { 111, 222, 333, 444, 999 }, result.Items.Select(item => item.WorkshopId));
        Assert.Empty(result.Issues);
    }

    [Fact]
    public void 有订阅记录且有目录时订阅与安装都是正证()
    {
        var root = BuildSteamTree(out _);
        var item = new SteamWorkshopReader().ReadApp(root, 730).Items.Single(i => i.WorkshopId == 111);

        Assert.Equal(EvidenceState.Positive, item.Subscription.State);
        Assert.Equal(EvidenceState.Positive, item.Install.State);
        Assert.NotNull(item.ContentPath);
        Assert.Equal(2048, item.SizeBytes);
    }

    [Fact]
    public void 只有目录没有订阅记录时订阅未知()
    {
        var root = BuildSteamTree(out _);
        var result = new SteamWorkshopReader().ReadApp(root, 730);

        var onlyDir = result.Items.Single(i => i.WorkshopId == 444);
        Assert.Equal(EvidenceState.Unknown, onlyDir.Subscription.State);
        Assert.Contains("不能据此认定已订阅", onlyDir.Subscription.Reason, StringComparison.Ordinal);
        Assert.Equal(EvidenceState.Positive, onlyDir.Install.State);
    }

    [Fact]
    public void ACF记录已安装但目录消失时安装未知()
    {
        var root = BuildSteamTree(out _);
        var item = new SteamWorkshopReader().ReadApp(root, 730).Items.Single(i => i.WorkshopId == 333);

        Assert.Equal(EvidenceState.Unknown, item.Install.State);
        Assert.Contains("内容目录不存在", item.Install.Reason, StringComparison.Ordinal);
        Assert.Null(item.ContentPath);
    }

    [Fact]
    public void 空subscribedby表示已取消订阅但内容仍在()
    {
        var root = BuildSteamTree(out _);
        var item = new SteamWorkshopReader().ReadApp(root, 730).Items.Single(i => i.WorkshopId == 222);

        Assert.Equal(EvidenceState.Negative, item.Subscription.State);
        Assert.Equal(EvidenceState.Positive, item.Install.State);
    }

    [Fact]
    public void 副库的物品带自己的库路径()
    {
        var root = BuildSteamTree(out var secondary);
        var item = new SteamWorkshopReader().ReadApp(root, 730).Items.Single(i => i.WorkshopId == 999);

        Assert.Equal(Path.GetFullPath(secondary), Path.GetFullPath(item.LibraryPath!));
    }

    [Fact]
    public void 缺少ACF时记问题清单且不臆测订阅()
    {
        var root = TestPaths.NewDirectory("steam-noacf");
        Directory.CreateDirectory(Path.Combine(root, "steamapps", "workshop", "content", "440", "555"));

        var result = new SteamWorkshopReader().ReadApp(root, 440);

        Assert.Single(result.Issues);
        Assert.Contains("缺少 appworkshop_440.acf", result.Issues[0], StringComparison.Ordinal);
        var item = Assert.Single(result.Items);
        Assert.Equal(EvidenceState.Unknown, item.Subscription.State);
        Assert.Equal(EvidenceState.Positive, item.Install.State);
    }

    [Fact]
    public void ACF损坏时把原因写进问题清单()
    {
        var root = TestPaths.NewDirectory("steam-broken");
        var workshop = Path.Combine(root, "steamapps", "workshop");
        Directory.CreateDirectory(workshop);
        File.WriteAllText(Path.Combine(workshop, "appworkshop_730.acf"), "\"AppWorkshop\" { \"appid\" \"730\" ");

        var result = new SteamWorkshopReader().ReadApp(root, 730);

        Assert.Empty(result.Items);
        Assert.Single(result.Issues);
        Assert.Contains("ACF 解析失败", result.Issues[0], StringComparison.Ordinal);
    }
}
