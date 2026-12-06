using Swg.Application.Abstractions;
using Swg.Application.Mods;
using Swg.Infrastructure.FileSystem;

namespace Swg.Infrastructure.Tests;

/// <summary>
/// 停用（隔离）/放回/删除。全部在临时目录里跑真实的目录移动与删除，
/// 断言重点：移动后原件不在了、隔离区有、记录对；删除后两边都没有；目标已存在时不许覆盖。
/// </summary>
public sealed class ModCleanupTests : IDisposable
{
    private readonly string _root = TestPaths.NewDirectory("mod-cleanup");
    private readonly FixedClock _clock = new(new DateTimeOffset(2026, 12, 6, 8, 0, 0, TimeSpan.Zero));
    private readonly FakeCleanupRepository _repository = new();
    private readonly ModCleanupService _service;

    public ModCleanupTests()
    {
        _service = new ModCleanupService(
            _repository,
            new ModCleanupGateway(),
            new Swg.Infrastructure.FileSystem.FileTree(),
            _clock,
            new NullLogger(),
            Path.Combine(_root, "Isolated"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private string MakeMod(long appId, long workshopId, params string[] files)
    {
        var directory = Path.Combine(_root, "content", appId.ToString(), workshopId.ToString());
        Directory.CreateDirectory(directory);
        foreach (var file in files)
        {
            var path = Path.Combine(directory, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, file);
        }

        return directory;
    }

    [Fact]
    public async Task 停用把整个目录移到隔离区并留下记录()
    {
        var source = MakeMod(646570, 1001, "a.txt", Path.Combine("sub", "b.txt"));

        var outcome = await _service.IsolateAsync(7, 646570, "1001", source, TestContext.Current.CancellationToken);

        Assert.True(outcome.Success, outcome.Message);
        Assert.Equal("isolate", outcome.Action);
        Assert.False(Directory.Exists(source));
        var isolated = _service.IsolatedPathFor(646570, "1001");
        Assert.True(Directory.Exists(isolated));
        Assert.True(File.Exists(Path.Combine(isolated, "sub", "b.txt")));

        var record = Assert.Single(_repository.Records);
        Assert.Equal(ModCleanupState.Isolated, record.State);
        Assert.Equal(source, record.OriginalPath);
        Assert.Equal(isolated, record.IsolatedPath);
    }

    [Fact]
    public async Task 放回把隔离副本移回原处()
    {
        var source = MakeMod(646570, 1002, "a.txt");
        await _service.IsolateAsync(7, 646570, "1002", source, TestContext.Current.CancellationToken);

        var outcome = await _service.ResumeAsync(7, TestContext.Current.CancellationToken);

        Assert.True(outcome.Success, outcome.Message);
        Assert.True(Directory.Exists(source));
        Assert.False(Directory.Exists(_service.IsolatedPathFor(646570, "1002")));
        Assert.Equal(ModCleanupState.Resumed, _repository.Records[0].State);
    }

    [Fact]
    public async Task 放回时原处已有目录就拒绝不覆盖()
    {
        var source = MakeMod(646570, 1003, "a.txt");
        await _service.IsolateAsync(7, 646570, "1003", source, TestContext.Current.CancellationToken);
        Directory.CreateDirectory(source);
        File.WriteAllText(Path.Combine(source, "mine.txt"), "别覆盖我");

        var outcome = await _service.ResumeAsync(7, TestContext.Current.CancellationToken);

        Assert.False(outcome.Success);
        Assert.Contains("已经有同名目录", outcome.Message);
        Assert.True(File.Exists(Path.Combine(source, "mine.txt")));
    }

    [Fact]
    public async Task 删除把本地目录抹掉并记一条删除记录()
    {
        var source = MakeMod(646570, 1004, "a.txt", Path.Combine("sub", "b.txt"));

        var outcome = await _service.DeleteAsync(7, 646570, "1004", source, TestContext.Current.CancellationToken);

        Assert.True(outcome.Success, outcome.Message);
        Assert.False(Directory.Exists(source));
        var record = Assert.Single(_repository.Records);
        Assert.Equal(ModCleanupState.Deleted, record.State);
    }

    [Fact]
    public async Task 已停用的模组删除时连隔离区那份一起清掉()
    {
        var source = MakeMod(646570, 1005, "a.txt");
        await _service.IsolateAsync(7, 646570, "1005", source, TestContext.Current.CancellationToken);

        var outcome = await _service.DeleteAsync(7, 646570, "1005", source, TestContext.Current.CancellationToken);

        Assert.True(outcome.Success, outcome.Message);
        Assert.False(Directory.Exists(_service.IsolatedPathFor(646570, "1005")));
        Assert.Equal(ModCleanupState.Deleted, _repository.Records[0].State);
    }

    [Fact]
    public async Task 本地已经没有目录时删除返回失败不改记录()
    {
        var outcome = await _service.DeleteAsync(7, 646570, "1006", Path.Combine(_root, "不存在"), TestContext.Current.CancellationToken);

        Assert.False(outcome.Success);
        Assert.Empty(_repository.Records);
    }

    [Fact]
    public async Task 隔离区已有同ID副本时停用直接拒绝()
    {
        var source = MakeMod(646570, 1007, "a.txt");
        var isolated = _service.IsolatedPathFor(646570, "1007");
        Directory.CreateDirectory(isolated);

        var outcome = await _service.IsolateAsync(7, 646570, "1007", source, TestContext.Current.CancellationToken);

        Assert.False(outcome.Success);
        Assert.Contains("隔离区里已经有同 ID 的副本", outcome.Message);
        Assert.True(Directory.Exists(source));
    }

    private sealed class FakeCleanupRepository : IModCleanupRepository
    {
        public List<ModCleanupRecord> Records { get; } = [];

        public Task<long> AddAsync(ModCleanupRecord record, CancellationToken cancellationToken)
        {
            var id = Records.Count + 1;
            Records.Add(record with { Id = id });
            return Task.FromResult((long)id);
        }

        public Task<IReadOnlyList<ModCleanupRecord>> ListByModAsync(long modId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<ModCleanupRecord>>(Records.Where(r => r.ModId == modId).ToList());

        public Task<ModCleanupRecord?> FindIsolatedAsync(long modId, CancellationToken cancellationToken)
            => Task.FromResult(Records.LastOrDefault(r => r.ModId == modId && r.State == ModCleanupState.Isolated));

        public Task UpdateStateAsync(long id, ModCleanupState state, DateTimeOffset updatedAt, CancellationToken cancellationToken)
        {
            var index = Records.FindIndex(r => r.Id == id);
            if (index >= 0)
            {
                Records[index] = Records[index] with { State = state, UpdatedAt = updatedAt };
            }

            return Task.CompletedTask;
        }
    }

    private sealed class FixedClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset UtcNow => now;

        public DateTimeOffset LocalNow => now;
    }

    private sealed class NullLogger : IAppLogger
    {
        public void Write(LogEntry entry)
        {
        }

        public void Info(string eventName, string message, IReadOnlyDictionary<string, object?>? fields = null)
        {
        }

        public void Warn(string eventName, string message, IReadOnlyDictionary<string, object?>? fields = null)
        {
        }

        public void Error(string eventName, string message, Exception? exception = null,
            IReadOnlyDictionary<string, object?>? fields = null)
        {
        }
    }
}
