using System.Text.Json;
using Swg.Application.Abstractions;
using Swg.Application.Library;
using Swg.Application.Protection;
using Swg.Application.Restore;
using Swg.Domain.Model;
using Swg.Infrastructure.FileSystem;
using Swg.Infrastructure.Windows;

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

    [Fact]
    public void 恢复成功后按条件重建硬链接且旧保护副本原样保留()
    {
        var env = new Env();
        env.SeedHardLinkProtection("readme.txt", "v0");
        // 模组被更新成 v1（新 inode），旧硬链接还指着 v0；现在从独立备份恢复成 v2。
        env.ReplaceTargetFile("readme.txt", "v1");
        env.WriteBackupFile("readme.txt", "v2");
        env.WriteManifest();
        env.AddBackup();

        var plan = env.Service.BuildPlan(7, 1623730, 555);
        Assert.True(plan.Planned, plan.Reason);

        var outcome = env.Service.Execute(plan.PlanId!.Value);

        // 恢复与保护是两个维度：恢复成功，保护重建成功，两者各自记录。
        Assert.Equal("succeeded", outcome.Status);
        Assert.NotNull(outcome.Protection);
        Assert.True(outcome.Protection!.Rebuilt, outcome.Protection.Reason);
        Assert.Equal("v2", File.ReadAllText(Path.Combine(env.Target, "readme.txt")));

        // 旧保护副本仍是恢复前的 v0：没有删除、没有覆盖。
        Assert.Equal("v0", File.ReadAllText(Path.Combine(env.ProtectionRoot, "readme.txt")));
        Assert.NotEqual(env.ProtectionRoot, outcome.Protection.RootPath);
        Assert.Equal("v2", File.ReadAllText(Path.Combine(outcome.Protection.RootPath!, "readme.txt")));
        Assert.True(env.Links.IsHardLinkTo(
            Path.Combine(outcome.Protection.RootPath!, "readme.txt"),
            Path.Combine(env.Target, "readme.txt")));
        Assert.Equal(ProtectionState.ProtectedLink, env.GetModState(7)!.Protection);
    }

    [Fact]
    public void 重建失败不改判恢复成功且保护维度单独记失败()
    {
        // 硬链接网关一律失败，模拟保护目录不可写/文件系统不支持：恢复本身仍然必须成功。
        var env = new Env(new FailingLinkGateway());
        env.SeedHardLinkProtection("readme.txt", "v0");
        env.ReplaceTargetFile("readme.txt", "v1");
        env.WriteBackupFile("readme.txt", "v2");
        env.WriteManifest();
        env.AddBackup();

        var plan = env.Service.BuildPlan(7, 1623730, 555);
        Assert.True(plan.Planned, plan.Reason);

        var outcome = env.Service.Execute(plan.PlanId!.Value);

        Assert.Equal("succeeded", outcome.Status);
        Assert.Equal(1, outcome.Restored);
        Assert.Equal("v2", File.ReadAllText(Path.Combine(env.Target, "readme.txt")));

        // 保护维度单独报失败；旧副本仍在原处，没有被删也没有被覆盖。
        Assert.NotNull(outcome.Protection);
        Assert.False(outcome.Protection!.Rebuilt);
        Assert.Equal(0, outcome.Protection.Linked);
        Assert.Equal(ProtectionState.Failed, env.GetModState(7)!.Protection);
        Assert.Equal("v0", File.ReadAllText(Path.Combine(env.ProtectionRoot, "readme.txt")));
        Assert.True(env.ProtectionRecordCount == 1, env.ProtectionRecordDump);
    }

    private sealed class FailingLinkGateway : IHardLinkGateway
    {
        public HardLinkResult TryCreate(string linkPath, string targetPath)
            => HardLinkResult.Fail("access_denied", "测试用：硬链接一律失败");

        public bool IsHardLinkTo(string linkPath, string targetPath) => false;
    }

    private sealed class Env
    {
        private readonly string _root = TestPaths.NewDirectory("restore");
        private readonly FakeProtectionRepository _protections = new();

        public Env(IHardLinkGateway? links = null)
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
            Links = links ?? new HardLinkGateway(Identity);
            Rebuild = new RestoreProtectionService(
                _protections,
                Mods,
                Identity,
                Links,
                tree,
                new FileHasher(),
                new FixedClock(),
                new NullLogger());
            Service = new RestoreService(
                _protections,
                Plans,
                tree,
                new FileHasher(),
                new FileCopier(),
                new FileMoveGateway(),
                locator,
                new FixedClock(),
                new NullLogger(),
                Rebuild);
        }

        public FileIdentityProbe Identity { get; } = new();

        public IHardLinkGateway Links { get; }

        private FakeModRepository Mods { get; } = new();

        public ModStateSnapshot? GetModState(long modId) => Mods.GetState(modId);

        public RestoreProtectionService Rebuild { get; }

        public int ProtectionRecordCount => _protections.Records.Count(record => record.Kind == "hard_link");

        public string ProtectionRecordDump => string.Join(" | ", _protections.Records.Select(record =>
            $"{record.Id}:{record.Kind}:{record.Root}:{record.RelativePath}:{record.VerifyState}"));
        public string ProtectionRoot => Path.Combine(_root, "protect", "1623730", "555");

        /// <summary>搭一个"恢复前已建硬链接保护"的现场：目标文件 + 旧保护副本 + 记录 + 已订阅状态。</summary>
        public void SeedHardLinkProtection(string relative, string content)
        {
            WriteTargetFile(relative, content);
            var linkPath = Path.Combine(ProtectionRoot, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(linkPath)!);
            Assert.True(new HardLinkGateway(Identity).TryCreate(linkPath, Path.Combine(Target, relative)).Created);

            _protections.Records.Add(new ProtectionRecord(
                99,
                7,
                "hard_link",
                ProtectionRoot,
                "1623730/555",
                content.Length,
                1,
                null,
                null,
                "unverified",
                null,
                null,
                new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero)));
            Mods.SetState(7, SubscriptionState.Subscribed, ProtectionState.ProtectedLink);
        }

        /// <summary>模拟文件被换成新内容（新 inode），旧硬链接仍指向旧数据。</summary>
        public void ReplaceTargetFile(string relative, string content)
        {
            var path = Path.Combine(Target, relative);
            File.Move(path, path + ".swg-bak-test");
            File.WriteAllText(path, content);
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

        private sealed class FakeModRepository : IModRepository
        {
            private readonly Dictionary<long, ModStateSnapshot> _states = [];

            public ModStateSnapshot? GetState(long modId) => _states.GetValueOrDefault(modId);

            public void SetState(long modId, SubscriptionState subscription, ProtectionState protection)
                => _states[modId] = new ModStateSnapshot(
                    modId,
                    subscription,
                    PlatformState.Unknown,
                    FileState.Unknown,
                    IntegrityState.Unknown,
                    protection,
                    UserManageState.Tracked,
                    new DateTimeOffset(2026, 12, 3, 12, 0, 0, TimeSpan.Zero));

            public Task<long> UpsertAsync(Mod mod, CancellationToken cancellationToken = default)
                => Task.FromResult(mod.Id);

            public Task<Mod?> FindByWorkshopIdAsync(long appId, string workshopId, CancellationToken cancellationToken = default)
                => Task.FromResult<Mod?>(null);

            public Task<ModStateSnapshot?> GetStateAsync(long modId, CancellationToken cancellationToken = default)
                => Task.FromResult(_states.GetValueOrDefault(modId));

            public Task SaveStateAsync(ModStateSnapshot state, CancellationToken cancellationToken = default)
            {
                _states[state.ModId] = state;
                return Task.CompletedTask;
            }

            public Task<IReadOnlyList<ModWithState>> ListAsync(int limit, CancellationToken cancellationToken = default)
                => Task.FromResult<IReadOnlyList<ModWithState>>([]);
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
