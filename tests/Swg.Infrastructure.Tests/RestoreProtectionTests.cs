using Swg.Application.Abstractions;
using Swg.Application.Protection;
using Swg.Domain.Model;
using Swg.Infrastructure.FileSystem;
using Swg.Infrastructure.Windows;
using Xunit;

namespace Swg.Infrastructure.Tests;

/// <summary>
/// A-023 / Q-11：恢复后条件重建硬链接。
/// 核心安全性质：绝不在旧保护路径上覆盖 → 有冲突时必须换新版本目录，旧副本原样保留；
/// 条件不满足就跳过并单独标记保护维度，恢复结论不受影响。
/// 这些用例跑真实 NTFS 硬链接，假实现证明不了"旧副本没被动过"。
/// </summary>
public sealed class RestoreProtectionTests
{
    private readonly string _root = TestPaths.NewDirectory("restore-protection");
    private readonly FileIdentityProbe _identity = new();
    private readonly HardLinkGateway _links;
    private readonly FileHasher _hasher = new();
    private readonly FakeModRepository _mods = new();
    private readonly FakeProtectionRepository _protections = new();
    private readonly RestoreProtectionService _service;

    public RestoreProtectionTests()
    {
        _links = new HardLinkGateway(_identity);
        _service = new RestoreProtectionService(
            _protections,
            _mods,
            _identity,
            _links,
            new FileTree(),
            _hasher,
            new FixedClock(),
            new NullLogger());
    }

    [Fact]
    public void 恢复改动过的文件后重建到新版本目录且旧副本一个字节都不变()
    {
        var (source, oldRoot) = SetupProtectedMod();
        var target = Path.Combine(source, "a.txt");
        var expected = ReplaceWithNewContent(target, "v2");

        var outcome = _service.Rebuild(7, source, [new RestoredFile("a.txt", expected)], restoreComplete: true);

        Assert.True(outcome.Rebuilt, outcome.Reason);
        Assert.NotNull(outcome.RootPath);
        Assert.NotEqual(oldRoot, outcome.RootPath);
        Assert.StartsWith(oldRoot + "-rebuild-", outcome.RootPath!, StringComparison.OrdinalIgnoreCase);

        // 旧保护副本仍是恢复前的数据：没有删除、没有覆盖、也没有被"改成新内容"。
        Assert.Equal("v1", File.ReadAllText(Path.Combine(oldRoot, "a.txt")));
        Assert.False(_links.IsHardLinkTo(Path.Combine(oldRoot, "a.txt"), target));

        // 新目录是当前内容的完整镜像，且真的是硬链接（共用同一份数据）。
        Assert.True(_links.IsHardLinkTo(Path.Combine(outcome.RootPath!, "a.txt"), target));
        Assert.Equal("v2", File.ReadAllText(Path.Combine(outcome.RootPath!, "a.txt")));
        Assert.True(_links.IsHardLinkTo(Path.Combine(outcome.RootPath!, "b.txt"), Path.Combine(source, "b.txt")));

        // 新版本单独一条记录；旧记录原样保留，不是"更新旧记录"，但登记为已被取代。
        Assert.Equal(2, _protections.Records.Count);
        Assert.Contains(_protections.Records, record => record.RelativePath.Contains("-rebuild-", StringComparison.Ordinal));
        Assert.Equal("superseded", _protections.Records[0].VerifyState);
        Assert.Equal(ProtectionState.ProtectedLink, _mods.GetState(7)!.Protection);
        Assert.Equal(2, outcome.Linked);
    }

    [Fact]
    public void 只新增文件时在原保护目录补齐而不是另起版本()
    {
        var (source, oldRoot) = SetupProtectedMod();
        File.WriteAllText(Path.Combine(source, "c.txt"), "new");
        var expectedA = _hasher.TryHash(Path.Combine(source, "a.txt")).Sha256!;

        var outcome = _service.Rebuild(7, source, [new RestoredFile("a.txt", expectedA)], restoreComplete: true);

        Assert.True(outcome.Rebuilt, outcome.Reason);
        Assert.Equal(oldRoot, outcome.RootPath);
        Assert.Equal(1, outcome.Linked);
        Assert.Equal(0, outcome.Skipped);
        Assert.True(_links.IsHardLinkTo(Path.Combine(oldRoot, "c.txt"), Path.Combine(source, "c.txt")));
        Assert.Single(_protections.Records);
        Assert.Equal(ProtectionState.ProtectedLink, _mods.GetState(7)!.Protection);
    }

    [Fact]
    public void 恢复有文件失败时不重建且保护维度单独记失败()
    {
        var (source, oldRoot) = SetupProtectedMod();
        var target = Path.Combine(source, "a.txt");
        var expected = ReplaceWithNewContent(target, "v2");

        var outcome = _service.Rebuild(7, source, [new RestoredFile("a.txt", expected)], restoreComplete: false);

        Assert.False(outcome.Rebuilt);
        Assert.Contains("失败", outcome.Reason!, StringComparison.Ordinal);
        Assert.Equal(ProtectionState.Failed, _mods.GetState(7)!.Protection);
        // 没动手：旧副本还在，也没多出记录。
        Assert.Equal("v1", File.ReadAllText(Path.Combine(oldRoot, "a.txt")));
        Assert.Single(_protections.Records);
    }

    [Fact]
    public void 订阅不是可靠确认的已订阅时不重建()
    {
        var (source, oldRoot) = SetupProtectedMod();
        _mods.SetState(7, SubscriptionState.Unsubscribed, ProtectionState.ProtectedLink);
        var target = Path.Combine(source, "a.txt");
        var expected = ReplaceWithNewContent(target, "v2");

        var outcome = _service.Rebuild(7, source, [new RestoredFile("a.txt", expected)], restoreComplete: true);

        Assert.False(outcome.Rebuilt);
        Assert.Contains("订阅", outcome.Reason!, StringComparison.Ordinal);
        Assert.Equal(ProtectionState.Failed, _mods.GetState(7)!.Protection);
        Assert.Single(_protections.Records);
        Assert.False(_links.IsHardLinkTo(Path.Combine(oldRoot, "a.txt"), target));
    }

    [Fact]
    public void 恢复结果复核哈希不一致时不重建()
    {
        var (source, _) = SetupProtectedMod();
        ReplaceWithNewContent(Path.Combine(source, "a.txt"), "v2");

        var outcome = _service.Rebuild(
            7,
            source,
            [new RestoredFile("a.txt", "deadbeef")],
            restoreComplete: true);

        Assert.False(outcome.Rebuilt);
        Assert.Contains("复核", outcome.Reason!, StringComparison.Ordinal);
        Assert.Equal(ProtectionState.Failed, _mods.GetState(7)!.Protection);
        Assert.Single(_protections.Records);
    }

    [Fact]
    public void 现有硬链接与当前文件一致时不做任何改动()
    {
        var (source, oldRoot) = SetupProtectedMod();
        var expected = _hasher.TryHash(Path.Combine(source, "a.txt")).Sha256!;

        var outcome = _service.Rebuild(7, source, [new RestoredFile("a.txt", expected)], restoreComplete: true);

        Assert.False(outcome.Rebuilt);
        Assert.Contains("无需重建", outcome.Reason!, StringComparison.Ordinal);
        Assert.Equal(ProtectionState.ProtectedLink, _mods.GetState(7)!.Protection);
        Assert.Single(_protections.Records);
        Assert.True(_links.IsHardLinkTo(Path.Combine(oldRoot, "a.txt"), Path.Combine(source, "a.txt")));
    }

    [Fact]
    public void 从未建过硬链接保护的模组不凭空重建()
    {
        var source = Path.Combine(_root, "content2", "1623730", "999");
        Directory.CreateDirectory(source);
        File.WriteAllText(Path.Combine(source, "x.txt"), "x");

        var outcome = _service.Rebuild(9, source, [], restoreComplete: true);

        Assert.False(outcome.Rebuilt);
        Assert.Contains("没有硬链接保护记录", outcome.Reason!, StringComparison.Ordinal);
        Assert.Empty(_protections.Records);
        Assert.Null(_mods.GetState(9));
    }

    // ---- 场景搭建 ----

    private (string Source, string OldRoot) SetupProtectedMod()
    {
        var source = Path.Combine(_root, "content", "1623730", "555");
        Directory.CreateDirectory(source);
        var a = Path.Combine(source, "a.txt");
        var b = Path.Combine(source, "b.txt");
        File.WriteAllText(a, "v1");
        File.WriteAllText(b, "keep");

        var oldRoot = Path.Combine(_root, "protect", "1623730", "555");
        Directory.CreateDirectory(oldRoot);
        Assert.True(_links.TryCreate(Path.Combine(oldRoot, "a.txt"), a).Created);
        Assert.True(_links.TryCreate(Path.Combine(oldRoot, "b.txt"), b).Created);

        _protections.Records.Add(new ProtectionRecord(
            1,
            7,
            "hard_link",
            oldRoot,
            "1623730/555",
            7,
            2,
            null,
            null,
            "unverified",
            null,
            null,
            new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero)));
        _mods.SetState(7, SubscriptionState.Subscribed, ProtectionState.ProtectedLink);
        return (source, oldRoot);
    }

    /// <summary>模拟恢复替换：旧文件改名留档，目标位置换成新内容（新 inode），旧硬链接仍指向旧数据。</summary>
    private string ReplaceWithNewContent(string target, string content)
    {
        File.Move(target, target + ".swg-bak-test");
        File.WriteAllText(target, content);
        return _hasher.TryHash(target).Sha256!;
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
            var stored = record with { Id = Records.Count + 1 };
            Records.Add(stored);
            return Task.FromResult(stored.Id);
        }

        public Task<IReadOnlyList<ProtectionRecord>> ListByModAsync(long modId, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<ProtectionRecord>>(
                Records.Where(record => record.ModId == modId).ToList());

        public Task<bool> ExistsAsync(long modId, string kind, string relativePath, CancellationToken cancellationToken = default)
            => Task.FromResult(Records.Any(record =>
                record.ModId == modId && record.Kind == kind && record.RelativePath == relativePath));

        public Task UpdateVerifyAsync(long id, string verifyState, DateTimeOffset? failedAt, string? reason, CancellationToken cancellationToken = default)
        {
            var index = Records.FindIndex(record => record.Id == id);
            if (index >= 0)
            {
                Records[index] = Records[index] with
                {
                    VerifyState = verifyState,
                    VerifyFailedAt = failedAt,
                    VerifyReason = reason
                };
            }

            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<ProtectionRecord>> ListByKindAsync(string kind, int limit, CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<ProtectionRecord>>(
                Records.Where(record => record.Kind == kind).Take(limit).ToList());
    }
}
