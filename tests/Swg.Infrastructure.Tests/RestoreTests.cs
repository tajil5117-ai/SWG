using System.Text.Json;
using Swg.Application.Abstractions;
using Swg.Application.Library;
using Swg.Application.Restore;
using Swg.Infrastructure.FileSystem;

namespace Swg.Infrastructure.Tests;

/// <summary>
/// 恢复的硬规则：只有验证通过的独立备份能当来源；先校验再顶替；原文件留档不删除；
/// 备份本身坏了就一个字节都不动（RES-001..014、SAFE-06/07/11）。
/// </summary>
public sealed class RestoreTests
{
    [Fact]
    public void 未校验的备份不能作为恢复来源()
    {
        var env = new Env();
        env.AddBackup(verifyState: "unverified");

        var summary = env.Service.BuildPlan(7, 1623730, 555);

        Assert.False(summary.Planned);
        Assert.Contains("未校验", summary.Reason!, StringComparison.Ordinal);
    }

    [Fact]
    public void 生成计划后执行能把文件还原并保留原文件()
    {
        var env = new Env();
        env.WriteBackupFile("readme.txt", "from-backup");
        env.WriteTargetFile("readme.txt", "modified-by-hand");
        env.AddBackup();
        env.WriteManifest();

        var plan = env.Service.BuildPlan(7, 1623730, 555);
        Assert.True(plan.Planned, plan.Reason);
        Assert.Equal(1, plan.FileCount);

        var outcome = env.Service.Execute(plan.PlanId!.Value);

        Assert.Equal("succeeded", outcome.Status);
        Assert.Equal(1, outcome.Restored);
        Assert.Equal("from-backup", File.ReadAllText(Path.Combine(env.Target, "readme.txt")));

        var preserved = Directory.GetFiles(env.Target, "readme.txt.swg-bak-*");
        Assert.Single(preserved);
        Assert.Equal("modified-by-hand", File.ReadAllText(preserved[0]));
    }

    [Fact]
    public void 备份文件被篡改时不动目标()
    {
        var env = new Env();
        env.WriteBackupFile("readme.txt", "original");
        env.WriteManifest();
        env.AddBackup();
        env.WriteTargetFile("readme.txt", "user-content");

        var plan = env.Service.BuildPlan(7, 1623730, 555);
        Assert.True(plan.Planned, plan.Reason);

        // 生成计划之后把备份内容改掉，模拟"备份在恢复前就已经坏了"。
        env.WriteBackupFile("readme.txt", "tampered");

        var outcome = env.Service.Execute(plan.PlanId!.Value);

        Assert.Equal("needs_review", outcome.Status);
        Assert.Equal(1, outcome.Failed);
        // 目标一个字节都不能变。
        Assert.Equal("user-content", File.ReadAllText(Path.Combine(env.Target, "readme.txt")));

        // 校验失败的样本会被改名留证（不是静默删掉），内容必须是我们取到的坏数据进行取证。
        var evidence = Directory.GetFiles(env.Target, "readme.txt.swg-bad-*");
        Assert.Single(evidence);
        Assert.Equal("tampered", File.ReadAllText(evidence[0]));
    }

    [Fact]
    public async Task 计划与明细都落库且状态可读()
    {
        var env = new Env();
        env.WriteBackupFile("a.txt", "A");
        env.WriteManifest();
        env.AddBackup();

        var plan = env.Service.BuildPlan(7, 1623730, 555);
        var token = TestContext.Current.CancellationToken;
        var record = await env.Plans.GetPlanAsync(plan.PlanId!.Value, token);
        var items = await env.Plans.ListItemsAsync(plan.PlanId.Value, token);

        Assert.NotNull(record);
        Assert.Equal("planned", record!.Status);
        Assert.Single(items);
        Assert.Equal("planned", items[0].Status);
    }

    private sealed class Env
    {
        private readonly string _root = TestPaths.NewDirectory("restore");
        private readonly FakeProtectionRepository _protections = new();

        public Env()
        {
            Backup = Path.Combine(_root, "backup");
            // 目标目录必须长得像真实的 Steam 内容目录，定位器才认得出。
            Target = Path.Combine(_root, "steamapps", "workshop", "content", "1623730", "555");
            Directory.CreateDirectory(Backup);
            Directory.CreateDirectory(Target);

            var tree = new FileTree();
            var locator = new WorkshopContentLocator(
                new FakeCopyRepository(Target, _root),
                new FakeRootRepository(_root),
                tree);
            Service = new RestoreService(
                _protections,
                Plans,
                tree,
                new FileHasher(),
                new FileCopier(),
                new FileMoveGateway(),
                locator,
                new FixedClock(),
                new NullLogger());
        }

        public string Backup { get; }

        public string Target { get; }

        public FakeRestoreRepository Plans { get; } = new();

        public RestoreService Service { get; }

        public void WriteBackupFile(string relative, string content)
        {
            var path = Path.Combine(Backup, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, content);
        }

        public void WriteTargetFile(string relative, string content)
        {
            var path = Path.Combine(Target, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, content);
        }

        public void WriteManifest()
        {
            var map = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (var path in Directory.GetFiles(Backup, "*", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(Backup, path);
                if (relative == "manifest.json")
                {
                    continue;
                }

                map[relative] = Convert.ToHexString(
                    System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
            }

            File.WriteAllText(
                Path.Combine(Backup, "manifest.json"),
                JsonSerializer.Serialize(map),
                new System.Text.UTF8Encoding(false));
        }

        public void AddBackup(string verifyState = "verified")
        {
            _protections.Records.Add(new ProtectionRecord(
                1,
                7,
                "independent",
                Backup,
                "20261203-120000",
                1,
                1,
                "deadbeef",
                verifyState == "verified" ? DateTimeOffset.UtcNow : null,
                verifyState,
                null,
                null,
                DateTimeOffset.UtcNow));
        }

        private sealed class FakeProtectionRepository : IProtectionRepository
        {
            public List<ProtectionRecord> Records { get; } = [];

            public Task<long> AddAsync(ProtectionRecord record, CancellationToken cancellationToken = default)
            {
                Records.Add(record);
                return Task.FromResult((long)Records.Count);
            }

            public Task<IReadOnlyList<ProtectionRecord>> ListByModAsync(long modId, CancellationToken cancellationToken = default)
                => Task.FromResult<IReadOnlyList<ProtectionRecord>>(Records.Where(record => record.ModId == modId).ToList());

            public Task<bool> ExistsAsync(long modId, string kind, string relativePath, CancellationToken cancellationToken = default)
                => Task.FromResult(Records.Any(record =>
                    record.ModId == modId && record.Kind == kind && record.RelativePath == relativePath));

            public Task UpdateVerifyAsync(long id, string verifyState, DateTimeOffset? failedAt, string? reason, CancellationToken cancellationToken = default)
                => Task.CompletedTask;

            public Task<IReadOnlyList<ProtectionRecord>> ListByKindAsync(string kind, int limit, CancellationToken cancellationToken = default)
                => Task.FromResult<IReadOnlyList<ProtectionRecord>>(Records.Where(record => record.Kind == kind).Take(limit).ToList());
        }

        private sealed class FakeCopyRepository(string target, string libraryRoot) : IModCopyRepository
        {
            public Task UpsertAsync(Swg.Domain.Model.ModCopy copy, CancellationToken cancellationToken = default)
                => Task.CompletedTask;

            public Task<IReadOnlyList<Swg.Domain.Model.ModCopy>> ListByModAsync(long modId, CancellationToken cancellationToken = default)
                => Task.FromResult<IReadOnlyList<Swg.Domain.Model.ModCopy>>(
                [
                    new Swg.Domain.Model.ModCopy(
                        1,
                        modId,
                        1,
                        Path.GetRelativePath(libraryRoot, target),
                        0,
                        true,
                        Swg.Domain.Model.FileState.Present,
                        Swg.Domain.Model.IntegrityState.Unknown,
                        Swg.Domain.Model.ProtectionState.Unprotected,
                        DateTimeOffset.UtcNow),
                ]);
        }

        private sealed class FakeRootRepository(string root) : ILibraryRootRepository
        {
            public Task UpsertAsync(string path, bool online, DateTimeOffset seenAt, CancellationToken cancellationToken = default)
                => Task.CompletedTask;

            public Task<IReadOnlyList<LibraryRootRecord>> ListAsync(CancellationToken cancellationToken = default)
                => Task.FromResult<IReadOnlyList<LibraryRootRecord>>([new LibraryRootRecord(1, root, true, DateTimeOffset.UtcNow)]);

            public Task<long?> FindIdByPathAsync(string path, CancellationToken cancellationToken = default)
                => Task.FromResult<long?>(1L);
        }
    }

    private sealed class FakeRestoreRepository : IRestoreRepository
    {
        private readonly List<RestorePlanRecord> _plans = [];
        private readonly List<RestoreItemRecord> _items = [];
        private long _nextPlan = 1;
        private long _nextItem = 1;

        public Task<long> CreatePlanAsync(RestorePlanRecord plan, IReadOnlyList<RestoreItemRecord> items, CancellationToken cancellationToken = default)
        {
            var id = _nextPlan++;
            _plans.Add(plan with { Id = id });
            foreach (var item in items)
            {
                _items.Add(item with { Id = _nextItem++, PlanId = id });
            }

            return Task.FromResult(id);
        }

        public Task<RestorePlanRecord?> GetPlanAsync(long planId, CancellationToken cancellationToken = default)
            => Task.FromResult(_plans.FirstOrDefault(plan => plan.Id == planId));

        public Task<IReadOnlyList<RestoreItemRecord>> ListItemsAsync(long planId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<RestoreItemRecord>>(_items.Where(item => item.PlanId == planId).ToList());

        public Task UpdateItemAsync(long itemId, string status, string? error, CancellationToken cancellationToken = default)
        {
            var index = _items.FindIndex(item => item.Id == itemId);
            if (index >= 0)
            {
                _items[index] = _items[index] with { Status = status, Error = error };
            }

            return Task.CompletedTask;
        }

        public Task UpdatePlanStatusAsync(long planId, string status, CancellationToken cancellationToken = default)
        {
            var index = _plans.FindIndex(plan => plan.Id == planId);
            if (index >= 0)
            {
                _plans[index] = _plans[index] with { Status = status };
            }

            return Task.CompletedTask;
        }
    }

    private sealed class FixedClock : IClock
    {
        public DateTimeOffset UtcNow { get; } = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

        public DateTimeOffset LocalNow => UtcNow.ToLocalTime();
    }

    private sealed class NullLogger : IAppLogger
    {
        public void Write(LogEntry entry)
        {
        }

        public void Info(string @event, string message, IReadOnlyDictionary<string, object?>? fields = null)
        {
        }

        public void Warn(string @event, string message, IReadOnlyDictionary<string, object?>? fields = null)
        {
        }

        public void Error(string @event, string message, Exception? exception = null, IReadOnlyDictionary<string, object?>? fields = null)
        {
        }
    }
}
