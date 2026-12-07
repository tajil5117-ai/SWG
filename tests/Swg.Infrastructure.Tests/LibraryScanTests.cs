using System.Text;
using Swg.Application.Abstractions;
using Swg.Application.Library;
using Swg.Domain.Model;
using Swg.Infrastructure.Data;
using Swg.Infrastructure.Data.Repositories;

namespace Swg.Infrastructure.Tests;

/// <summary>
/// 资料库扫描的集成测试：真实 SQLite + 假 Steam 源。
/// 重点不是"能写进去"，而是"不该被覆盖的东西没被覆盖"。
/// </summary>
public sealed class LibraryScanTests : IAsyncLifetime
{
    private SwgDatabase _database = null!;
    private ModRepository _mods = null!;
    private LibraryRootRepository _roots = null!;
    private ModCopyRepository _copies = null!;

    public async ValueTask InitializeAsync()
    {
        var directory = TestPaths.NewDirectory("library-scan");
        _database = new SwgDatabase(DatabaseOptions.ForDataRoot(directory));
        await _database.InitializeAsync(TestContext.Current.CancellationToken);
        _mods = new ModRepository(_database);
        _roots = new LibraryRootRepository(_database);
        _copies = new ModCopyRepository(_database);
    }

    public async ValueTask DisposeAsync() => await _database.DisposeAsync();

    private LibraryScanService NewService(FakeWorkshopSource source)
        => new(source, _mods, _roots, _copies, new GameRepository(_database), new Swg.Infrastructure.Steam.WorkshopMetadataReader(), new FixedClock(), new CollectingLogger());

    private static WorkshopItemSnapshot Item(
        long appId,
        long workshopId,
        EvidenceState subscription,
        EvidenceState install,
        string? relative = null)
        => new(
            appId,
            workshopId,
            @"E:\Steam",
            relative is null ? null : Path.Combine(@"E:\Steam", relative),
            relative,
            1024,
            new DateTimeOffset(2026, 12, 2, 8, 0, 0, TimeSpan.Zero),
            subscription switch
            {
                EvidenceState.Positive => SubscriptionEvidence.Subscribed("测试"),
                EvidenceState.Negative => SubscriptionEvidence.NotSubscribed("测试"),
                _ => SubscriptionEvidence.Unknown("测试"),
            },
            install switch
            {
                EvidenceState.Positive => InstallEvidence.Installed("测试"),
                EvidenceState.Negative => InstallEvidence.NotInstalled("测试"),
                _ => InstallEvidence.Unknown("测试"),
            });

    private static FakeWorkshopSource Source(params (long AppId, WorkshopItemSnapshot[] Items)[] apps)
    {
        var source = new FakeWorkshopSource { Location = new SteamLocation(@"E:\Steam", "测试") };
        source.Libraries.Add(new WorkshopLibrary(@"E:\Steam", apps.Length));

        foreach (var (appId, items) in apps)
        {
            source.Apps.Add(appId);
            source.Items[appId] = items.ToList();
        }

        return source;
    }

    [Fact]
    public async Task 首次扫描写入档案状态与副本()
    {
        var source = Source((1623730, [
            Item(1623730, 3000001, EvidenceState.Positive, EvidenceState.Positive,
                @"steamapps\workshop\content\1623730\3000001"),
        ]));

        var summary = await NewService(source).ScanAsync(false, TestContext.Current.CancellationToken);

        Assert.True(summary.SteamLocated);
        Assert.Equal(1, summary.ItemCount);
        Assert.Equal(1, summary.Created);

        var mod = await _mods.FindByWorkshopIdAsync(1623730, "3000001", TestContext.Current.CancellationToken);
        Assert.NotNull(mod);
        var state = await _mods.GetStateAsync(mod!.Id, TestContext.Current.CancellationToken);
        Assert.Equal(SubscriptionState.Subscribed, state!.Subscription);
        Assert.Equal(FileState.Present, state.File);
        Assert.Equal(PlatformState.Unknown, state.Platform);
        Assert.Equal(ProtectionState.Unprotected, state.Protection);

        var copies = await _copies.ListByModAsync(mod.Id, TestContext.Current.CancellationToken);
        Assert.Single(copies);
        Assert.EndsWith(@"3000001", copies[0].RelativePath, StringComparison.Ordinal);
    }

    [Fact]
    public async Task 同一棵树扫两遍不产生重复档案()
    {
        var source = Source((1623730, [
            Item(1623730, 3000001, EvidenceState.Positive, EvidenceState.Positive, "a"),
            Item(1623730, 3000002, EvidenceState.Positive, EvidenceState.Negative),
        ]));

        var token = TestContext.Current.CancellationToken;
        var first = await NewService(source).ScanAsync(false, token);
        var second = await NewService(source).ScanAsync(false, token);

        Assert.Equal(2, first.Created);
        Assert.Equal(0, second.Created);
        Assert.Equal(2, second.Updated);

        var all = await _mods.ListAsync(100, token);
        Assert.Equal(2, all.Count);
        Assert.Single(await _roots.ListAsync(token));
    }

    [Fact]
    public async Task 扫描不得覆盖用户管理与保护状态()
    {
        var source = Source((646570, [Item(646570, 2211001, EvidenceState.Positive, EvidenceState.Positive)]));

        var token = TestContext.Current.CancellationToken;
        await NewService(source).ScanAsync(false, token);

        var mod = await _mods.FindByWorkshopIdAsync(646570, "2211001", token);
        Assert.NotNull(mod);
        await _mods.SaveStateAsync(
            new ModStateSnapshot(
                mod!.Id,
                SubscriptionState.Subscribed,
                PlatformState.DelistedSuspected,
                FileState.Present,
                IntegrityState.Verified,
                ProtectionState.ProtectedLink,
                UserManageState.Ignored,
                new DateTimeOffset(2026, 12, 2, 9, 0, 0, TimeSpan.Zero)),
            token);

        await NewService(source).ScanAsync(false, token);

        var after = await _mods.GetStateAsync(mod.Id, token);
        Assert.Equal(UserManageState.Ignored, after!.UserManage);
        Assert.Equal(ProtectionState.ProtectedLink, after.Protection);
        Assert.Equal(IntegrityState.Verified, after.Integrity);
        Assert.Equal(PlatformState.DelistedSuspected, after.Platform);
    }

    [Fact]
    public async Task 订阅证据未知时不得写成已订阅()
    {
        var source = Source((730, [Item(730, 999001, EvidenceState.Unknown, EvidenceState.Positive)]));

        var token = TestContext.Current.CancellationToken;
        await NewService(source).ScanAsync(false, token);

        var mod = await _mods.FindByWorkshopIdAsync(730, "999001", token);
        Assert.NotNull(mod);
        var state = await _mods.GetStateAsync(mod!.Id, token);
        Assert.Equal(SubscriptionState.Unknown, state!.Subscription);
    }

    [Fact]
    public async Task 掉线的库只登记为离线并留下问题记录()
    {
        var source = Source();
        source.Libraries.Clear();
        source.Libraries.Add(new WorkshopLibrary(@"E:\Steam", 0));
        source.Libraries.Add(new WorkshopLibrary(@"F:\SteamLibrary", 0));
        source.Offline.Add(@"F:\SteamLibrary");

        var summary = await NewService(source).ScanAsync(false, TestContext.Current.CancellationToken);

        Assert.Contains(summary.Issues, issue => issue.Contains(@"F:\SteamLibrary", StringComparison.Ordinal));
        var roots = await _roots.ListAsync(TestContext.Current.CancellationToken);
        Assert.Equal(2, roots.Count);
        Assert.False(roots.Single(root => root.Path == @"F:\SteamLibrary").Online);
        Assert.True(roots.Single(root => root.Path == @"E:\Steam").Online);
    }

    [Fact]
    public async Task 元数据根是数组时只少一个名字_不中止整次扫描()
    {
        var content = TestPaths.NewDirectory("array-root-content");
        File.WriteAllText(Path.Combine(content, "mod.json"), "[{\"name\":\"数组根\"}]", Encoding.UTF8);

        var broken = new WorkshopItemSnapshot(
            2868840,
            9000001,
            content,
            content,
            null,
            1024,
            new DateTimeOffset(2026, 12, 2, 8, 0, 0, TimeSpan.Zero),
            SubscriptionEvidence.Subscribed("测试"),
            InstallEvidence.Installed("测试"));

        var source = Source(
            (2868840, [broken]),
            (4348910, [Item(4348910, 9100001, EvidenceState.Positive, EvidenceState.Positive)]));

        var summary = await NewService(source).ScanAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(summary.SteamLocated);
        var rows = await _mods.ListAsync(100, TestContext.Current.CancellationToken);
        Assert.Contains(rows, row => row.Mod.AppId == 2868840 && row.Mod.WorkshopId == "9000001");
        Assert.Contains(rows, row => row.Mod.AppId == 4348910 && row.Mod.WorkshopId == "9100001");
        var stored = rows.Single(row => row.Mod.WorkshopId == "9000001");
        Assert.Equal("工坊物品 9000001", stored.Mod.Name);
        Assert.Null(stored.Mod.DisplayName);
    }

    [Fact]
    public async Task 一个AppID读取失败不影响后面的AppID并留下问题记录()
    {
        var source = Source(
            (241100, [Item(241100, 8000001, EvidenceState.Positive, EvidenceState.Positive)]),
            (2868840, [Item(2868840, 9000001, EvidenceState.Positive, EvidenceState.Positive)]));
        source.Throwing.Add(241100);

        var summary = await NewService(source).ScanAsync(cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(summary.SteamLocated);
        Assert.Contains(summary.Issues, issue => issue.Contains("241100", StringComparison.Ordinal));
        var rows = await _mods.ListAsync(100, TestContext.Current.CancellationToken);
        Assert.Contains(rows, row => row.Mod.WorkshopId == "9000001");
        Assert.DoesNotContain(rows, row => row.Mod.WorkshopId == "8000001");
    }

    [Fact]
    public async Task 找不到Steam时不写任何档案且说明原因()
    {
        var source = new FakeWorkshopSource { Location = null };

        var summary = await NewService(source).ScanAsync(false, TestContext.Current.CancellationToken);

        Assert.False(summary.SteamLocated);
        Assert.Single(summary.Issues);
        Assert.Contains("未检测到 Steam 安装", summary.Issues[0], StringComparison.Ordinal);
        Assert.Empty(await _mods.ListAsync(100, TestContext.Current.CancellationToken));
        Assert.Empty(await _roots.ListAsync(TestContext.Current.CancellationToken));
    }

    private sealed class FakeWorkshopSource : IWorkshopSource
    {
        public SteamLocation? Location { get; set; }

        public List<WorkshopLibrary> Libraries { get; } = [];

        public HashSet<string> Offline { get; } = new(StringComparer.OrdinalIgnoreCase);

        public List<long> Apps { get; } = [];

        public Dictionary<long, List<WorkshopItemSnapshot>> Items { get; } = [];

        /// <summary>这些 AppID 的 ReadApp 会抛 IOException，用来验证“一个 AppID 失败不拖累后面的”。</summary>
        public HashSet<long> Throwing { get; } = [];

        public SteamLocation? Locate() => Location;

        public IReadOnlyList<WorkshopLibrary> ListLibraries(string steamRoot) => Libraries;

        public bool IsLibraryOnline(string libraryPath) => !Offline.Contains(libraryPath);

        public IReadOnlyList<long> ListAppIds(string steamRoot) => Apps;

        public IReadOnlyList<InstalledGame> ListInstalledGames(string steamRoot) => [];

        public WorkshopSourceResult ReadApp(string steamRoot, long appId)
        {
            if (Throwing.Contains(appId))
            {
                throw new IOException("测试用：这个 AppID 读不出来");
            }

            return new(appId, Items.TryGetValue(appId, out var items) ? items : [], []);
        }
    }

    private sealed class FixedClock : IClock
    {
        private static readonly DateTimeOffset FixedNow = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

        public DateTimeOffset UtcNow => FixedNow;

        public DateTimeOffset LocalNow => FixedNow;
    }

    private sealed class CollectingLogger : IAppLogger
    {
        public List<string> Messages { get; } = [];

        public void Write(LogEntry entry) => Messages.Add($"{entry.Level}:{entry.Event}:{entry.Message}");

        public void Info(string eventName, string message, IReadOnlyDictionary<string, object?>? fields = null)
            => Messages.Add($"Info:{eventName}:{message}");

        public void Warn(string eventName, string message, IReadOnlyDictionary<string, object?>? fields = null)
            => Messages.Add($"Warn:{eventName}:{message}");

        public void Error(string eventName, string message, Exception? exception = null, IReadOnlyDictionary<string, object?>? fields = null)
            => Messages.Add($"Error:{eventName}:{message}");
    }
}
