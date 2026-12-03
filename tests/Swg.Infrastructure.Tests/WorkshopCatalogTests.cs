using System.Text.Json;
using Swg.Application.Workshop;
using Swg.Application.Abstractions;
using Swg.Infrastructure.Steam;

namespace Swg.Infrastructure.Tests;

/// <summary>
/// 工坊公开信息只用于展示：解析要稳，失败要留痕，绝不能被当成“下架”判决。
/// </summary>
public sealed class WorkshopCatalogTests
{
    [Fact]
    public void 解析正常响应_标题封面可见性都拿到()
    {
        using var document = JsonDocument.Parse(
            """
            {
              "response": {
                "result": 1,
                "publishedfiledetails": [
                  {
                    "publishedfileid": "531015782",
                    "result": 1,
                    "title": "Butcher Class Mod",
                    "preview_url": "https://images.steamusercontent.com/x.jpg",
                    "visibility": 0,
                    "subscriptions": 12345,
                    "banned": false
                  }
                ]
              }
            }
            """);

        var batch = SteamWorkshopCatalogGateway.Parse(document, [531015782]);

        var entry = Assert.Single(batch.Entries);
        Assert.Equal(CatalogOutcome.Found, entry.Outcome);
        Assert.Equal("Butcher Class Mod", entry.Title);
        Assert.Equal(0, entry.Visibility);
        Assert.False(entry.Banned);
    }

    [Fact]
    public void result_不是1_记成查不到_但不算下架判决()
    {
        using var document = JsonDocument.Parse(
            """{ "response": { "publishedfiledetails": [ { "publishedfileid": "42", "result": 9 } ] } }""");

        var entry = Assert.Single(SteamWorkshopCatalogGateway.Parse(document, [42]).Entries);

        Assert.Equal(CatalogOutcome.NotFound, entry.Outcome);
        Assert.Contains("result=9", entry.Detail);
    }

    [Fact]
    public void 响应里缺少某个id时_那条按查不到处理而不是丢掉()
    {
        using var document = JsonDocument.Parse(
            """{ "response": { "publishedfiledetails": [ { "publishedfileid": "1", "result": 1, "title": "A" } ] } }""");

        var batch = SteamWorkshopCatalogGateway.Parse(document, [1, 2]);

        Assert.Equal(2, batch.Entries.Count);
        Assert.Equal(CatalogOutcome.NotFound, batch.Entries[1].Outcome);
    }

    [Fact]
    public void 结构不对时整批记解析失败()
    {
        using var document = JsonDocument.Parse("""{ "unexpected": true }""");

        var batch = SteamWorkshopCatalogGateway.Parse(document, [7]);

        Assert.Equal(CatalogOutcome.ParseError, Assert.Single(batch.Entries).Outcome);
        Assert.NotNull(batch.Error);
    }

    [Fact]
    public async Task 网络失败时只记账_不写六维状态()
    {
        var repository = new FakeCatalogRepository([[11, 12]]);
        var sync = new WorkshopCatalogSync(
            new AlwaysFailingGateway(),
            repository,
            new FixedClock(),
            new NullLogger());

        var summary = await sync.SyncAsync(730, 10, TestContext.Current.CancellationToken);

        Assert.Equal(2, summary.Requested);
        Assert.Equal(2, summary.Failed);
        Assert.Equal(0, summary.Found);
        Assert.All(repository.Saved, entries =>
            Assert.All(entries, entry => Assert.Equal(CatalogOutcome.NetworkError, entry.Outcome)));
    }

    [Fact]
    public async Task 没有过期条目时不发请求()
    {
        var repository = new FakeCatalogRepository([]);
        var gateway = new CountingGateway();
        var sync = new WorkshopCatalogSync(gateway, repository, new FixedClock(), new NullLogger());

        var summary = await sync.SyncAsync(730, 10, TestContext.Current.CancellationToken);

        Assert.Equal(0, summary.Requested);
        Assert.Equal(0, gateway.Calls);
    }

    private sealed class AlwaysFailingGateway : IWorkshopCatalogGateway
    {
        public Task<CatalogBatch> LookupAsync(IReadOnlyList<long> workshopIds, CancellationToken cancellationToken = default)
            => Task.FromResult(new CatalogBatch(
                workshopIds.Select(id => new CatalogEntry(id, CatalogOutcome.NetworkError, Detail: "blocked")).ToList(),
                "blocked"));
    }

    private sealed class CountingGateway : IWorkshopCatalogGateway
    {
        public int Calls { get; private set; }

        public Task<CatalogBatch> LookupAsync(IReadOnlyList<long> workshopIds, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromResult(new CatalogBatch([]));
        }
    }

    private sealed class FakeCatalogRepository(IReadOnlyList<IReadOnlyList<long>> batches) : IWorkshopCatalogRepository
    {
        public List<IReadOnlyList<CatalogEntry>> Saved { get; } = [];
        private int _index;

        public Task UpsertManyAsync(long appId, IReadOnlyList<CatalogEntry> entries, DateTimeOffset checkedAt, CancellationToken cancellationToken = default)
        {
            Saved.Add(entries);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<CatalogRecord>> ListAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<CatalogRecord>>([]);

        public Task<IReadOnlyList<long>> ListStaleAsync(TimeSpan maxAge, DateTimeOffset now, int limit, CancellationToken cancellationToken = default)
            => Task.FromResult(batches.Count > _index ? batches[_index++] : []);
    }

    private sealed class FixedClock : IClock
    {
        public DateTimeOffset UtcNow { get; } = new(2026, 12, 3, 13, 0, 0, TimeSpan.Zero);

        public DateTimeOffset LocalNow => UtcNow.ToLocalTime();
    }

    private sealed class NullLogger : IAppLogger
    {
        public void Write(LogEntry entry) { }
        public void Info(string eventName, string message, IReadOnlyDictionary<string, object?>? fields = null) { }
        public void Warn(string eventName, string message, IReadOnlyDictionary<string, object?>? fields = null) { }
        public void Error(string eventName, string message, Exception? exception = null, IReadOnlyDictionary<string, object?>? fields = null) { }
    }
}
