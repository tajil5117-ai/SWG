using Swg.Application.Abstractions;
using Swg.Application.Rules;
using Swg.Infrastructure.Data;
using Swg.Infrastructure.Data.Repositories;

namespace Swg.Infrastructure.Tests;

public sealed class OperationLogRepositoryTests : IAsyncLifetime
{
    private SwgDatabase _database = null!;
    private OperationLogRepository _repository = null!;

    public async ValueTask InitializeAsync()
    {
        var directory = TestPaths.NewDirectory("oplog");
        _database = new SwgDatabase(DatabaseOptions.ForDataRoot(directory));
        await _database.InitializeAsync(TestContext.Current.CancellationToken);
        _repository = new OperationLogRepository(_database);
    }

    public async ValueTask DisposeAsync() => await _database.DisposeAsync();

    [Fact]
    public async Task 写入后按倒序读回且等级与详情不丢()
    {
        var token = TestContext.Current.CancellationToken;
        var first = new OperationLogEntry(
            new DateTimeOffset(2026, 12, 2, 1, 0, 0, TimeSpan.Zero),
            "scan", "quick-scan.start", "library:A", "running", OperationLevel.ReadOnly, """{"files":0}""", 12);
        var second = new OperationLogEntry(
            new DateTimeOffset(2026, 12, 2, 1, 5, 0, TimeSpan.Zero),
            "restore", "restore.execute", "mod:42", "succeeded", OperationLevel.RequiresConfirmation,
            """{"files":17}""", 830);

        await _repository.AppendAsync(first, token);
        await _repository.AppendAsync(second, token);

        var recent = await _repository.RecentAsync(10, token);

        Assert.Equal(2, recent.Count);
        Assert.Equal("restore.execute", recent[0].Action);
        Assert.Equal(OperationLevel.RequiresConfirmation, recent[0].RiskLevel);
        Assert.Equal(830, recent[0].DurationMs);
        Assert.Equal("""{"files":17}""", recent[0].DetailJson);
        Assert.Equal("quick-scan.start", recent[1].Action);
        Assert.Equal(OperationLevel.ReadOnly, recent[1].RiskLevel);
    }

    [Fact]
    public async Task L3_也能记进日志但不会被误标成低风险()
    {
        var token = TestContext.Current.CancellationToken;
        await _repository.AppendAsync(
            new OperationLogEntry(
                DateTimeOffset.UtcNow, "cleanup", "delete.original", "mod:7", "blocked",
                OperationLevel.Forbidden, null, null),
            token);

        var recent = await _repository.RecentAsync(1, token);

        Assert.Equal(OperationLevel.Forbidden, recent[0].RiskLevel);
        Assert.Equal("blocked", recent[0].Result);
    }
}
