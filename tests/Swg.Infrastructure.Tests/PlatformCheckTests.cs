using Swg.Application.Abstractions;
using Swg.Application.Probe;
using Swg.Infrastructure.Steam;
using Swg.Domain.Model;

namespace Swg.Infrastructure.Tests;

/// <summary>
/// 平台状态判定的硬规则：网络失败不等于下架、单次异常不认定下架、双重证据且间隔 ≥6 小时才算下架。
/// （《03 自动监控与扫描规范》§10，《06 技术架构》§8.3，测试方案的 WEB-001..010 与 SAFE-03/04）
/// </summary>
public sealed class PlatformCheckTests
{
    [Fact]
    public async Task 单次不存在只标疑似不判下架()
    {
        var (service, mods, clock) = Build(1, ProbeOutcome.NotAvailable);
        clock.UtcNow = new DateTimeOffset(2026, 12, 3, 10, 0, 0, TimeSpan.Zero);

        var summary = await service.RunAsync(10, TestContext.Current.CancellationToken);

        Assert.Equal(1, summary.Probed);
        Assert.Equal(1, summary.Suspected);
        Assert.Equal(0, summary.Delisted);
        Assert.Equal(PlatformState.DelistedSuspected, (await mods.GetStateAsync(1, TestContext.Current.CancellationToken))!.Platform);
    }

    [Fact]
    public async Task 两次有效证据间隔六小时以上才判下架()
    {
        var (service, mods, clock) = Build(1, ProbeOutcome.NotAvailable);
        clock.UtcNow = new DateTimeOffset(2026, 12, 3, 10, 0, 0, TimeSpan.Zero);
        await service.RunAsync(10, TestContext.Current.CancellationToken);

        clock.UtcNow = clock.UtcNow.AddHours(6).AddMinutes(1);
        var second = await service.RunAsync(10, TestContext.Current.CancellationToken);

        Assert.Equal(1, second.Delisted);
        Assert.Equal(PlatformState.Delisted, (await mods.GetStateAsync(1, TestContext.Current.CancellationToken))!.Platform);
    }

    [Fact]
    public async Task 间隔不足六小时直接跳过不重复请求()
    {
        var (service, _, clock) = Build(1, ProbeOutcome.NotAvailable);
        clock.UtcNow = new DateTimeOffset(2026, 12, 3, 10, 0, 0, TimeSpan.Zero);
        await service.RunAsync(10, TestContext.Current.CancellationToken);

        clock.UtcNow = clock.UtcNow.AddHours(2);
        var second = await service.RunAsync(10, TestContext.Current.CancellationToken);

        Assert.Equal(0, second.Probed);
        Assert.Equal(1, second.SkippedByInterval);
    }

    [Fact]
    public async Task 超时不算证据也不会推翻已成立的下架()
    {
        var (service, mods, clock) = Build(1, ProbeOutcome.NotAvailable, ProbeOutcome.NotAvailable, ProbeOutcome.Timeout);
        clock.UtcNow = new DateTimeOffset(2026, 12, 3, 10, 0, 0, TimeSpan.Zero);
        await service.RunAsync(10, TestContext.Current.CancellationToken);
        clock.UtcNow = clock.UtcNow.AddHours(7);
        var second = await service.RunAsync(10, TestContext.Current.CancellationToken);
        Assert.Equal(1, second.Probed);
        Assert.Equal(1, second.Delisted);
        Assert.Equal(PlatformState.Delisted, (await mods.GetStateAsync(1, TestContext.Current.CancellationToken))!.Platform);

        clock.UtcNow = clock.UtcNow.AddHours(7);
        var third = await service.RunAsync(10, TestContext.Current.CancellationToken);

        // 这次探测没拿到确定答案：计入 unknown 的问题清单，但平台维度仍保留下架判定，不能被"没结果"洗回可用。
        Assert.Equal(1, third.Probed);
        var issue = Assert.Single(third.Issues);
        Assert.Contains("Timeout", issue, StringComparison.Ordinal);
        Assert.Equal(PlatformState.Delisted, (await mods.GetStateAsync(1, TestContext.Current.CancellationToken))!.Platform);
    }

    [Fact]
    public async Task 重新存在则恢复可用并作废旧的下架判断()
    {
        var (service, mods, clock) = Build(
            1,
            ProbeOutcome.NotAvailable,
            ProbeOutcome.NotAvailable,
            ProbeOutcome.Available);
        clock.UtcNow = new DateTimeOffset(2026, 12, 3, 10, 0, 0, TimeSpan.Zero);
        await service.RunAsync(10, TestContext.Current.CancellationToken);
        clock.UtcNow = clock.UtcNow.AddHours(7);
        var second = await service.RunAsync(10, TestContext.Current.CancellationToken);
        Assert.Equal(1, second.Probed);
        Assert.Equal(1, second.Delisted);
        Assert.Equal(PlatformState.Delisted, (await mods.GetStateAsync(1, TestContext.Current.CancellationToken))!.Platform);

        clock.UtcNow = clock.UtcNow.AddHours(7);
        var third = await service.RunAsync(10, TestContext.Current.CancellationToken);

        Assert.Equal(1, third.StillAvailable);
        Assert.Equal(PlatformState.Available, (await mods.GetStateAsync(1, TestContext.Current.CancellationToken))!.Platform);
    }

    [Fact]
    public async Task 单次检查有条数上限且优先查最久没查过的()
    {
        var (service, _, clock) = Build(3, ProbeOutcome.Available);
        clock.UtcNow = new DateTimeOffset(2026, 12, 3, 10, 0, 0, TimeSpan.Zero);

        var summary = await service.RunAsync(2, TestContext.Current.CancellationToken);

        Assert.Equal(3, summary.Candidates);
        Assert.Equal(2, summary.Probed);
    }

    [Fact]
    public void 页面分类器只认确定信号()
    {
        Assert.Equal(ProbeOutcome.Available, HttpWorkshopProbeGateway.Classify(200, "<div class=\"workshopItemTitle\">x</div>").Outcome);
        Assert.Equal(ProbeOutcome.NotAvailable, HttpWorkshopProbeGateway.Classify(200, "<div class=\"error_ctn\">This item has been removed</div>").Outcome);
        Assert.Equal(ProbeOutcome.ParseError, HttpWorkshopProbeGateway.Classify(200, "<html>maintenance</html>").Outcome);
    }

    private static (PlatformCheckService Service, FakeModRepository Mods, MutableClock Clock) Build(int modCount, params ProbeOutcome[] outcomes)
    {
        var mods = new FakeModRepository();
        var probes = new FakeProbeRepository();
        var clock = new MutableClock(new DateTimeOffset(2026, 12, 3, 9, 0, 0, TimeSpan.Zero));
        var gateway = new FakeGateway(outcomes);

        for (var i = 1; i <= modCount; i++)
        {
            mods.Add(new Mod(
                i,
                1623730,
                (1000 + i).ToString(System.Globalization.CultureInfo.InvariantCulture),
                $"模组{i}",
                null,
                ModSource.Workshop,
                IdentityConfidence.Confirmed,
                clock.UtcNow,
                null,
                null,
                false));
        }

        var service = new PlatformCheckService(gateway, probes, mods, clock, new NullLogger(), TimeSpan.Zero);
        return (service, mods, clock);
    }

    private static (PlatformCheckService Service, FakeModRepository Mods, MutableClock Clock) Build(
        int modCount,
        IDelistedBackupHook hook,
        params ProbeOutcome[] outcomes)
    {
        var (service, mods, clock) = Build(modCount, outcomes);
        var withHook = new PlatformCheckService(
            new FakeGateway(outcomes),
            new FakeProbeRepository(),
            mods,
            clock,
            new NullLogger(),
            TimeSpan.Zero,
            hook);
        return (withHook, mods, clock);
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

    private sealed class FakeGateway(params ProbeOutcome[] outcomes) : IWorkshopProbeGateway
    {
        private int _index;

        public ProbeResult Probe(long appId, long workshopId, CancellationToken cancellationToken = default)
        {
            var outcome = outcomes.Length == 0
                ? ProbeOutcome.Available
                : outcomes[Math.Min(_index, outcomes.Length - 1)];
            _index++;
            return new ProbeResult(outcome, outcome == ProbeOutcome.Available ? 200 : null, null);
        }
    }

    private sealed class MutableClock(DateTimeOffset now) : IClock
    {
        public DateTimeOffset UtcNow { get; set; } = now;

        public DateTimeOffset LocalNow => UtcNow.ToLocalTime();
    }

    private sealed class FakeProbeRepository : IWorkshopProbeRepository
    {
        private readonly List<WorkshopProbeRecord> _records = [];

        public Task AddAsync(WorkshopProbeRecord record, CancellationToken cancellationToken = default)
        {
            _records.Add(record);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<WorkshopProbeRecord>> ListRecentAsync(
            long appId,
            long workshopId,
            int limit,
            CancellationToken cancellationToken = default)
        {
            IReadOnlyList<WorkshopProbeRecord> result = _records
                .Where(record => record.AppId == appId && record.WorkshopId == workshopId)
                .OrderByDescending(record => record.CheckedAt)
                .Take(limit)
                .ToList();
            return Task.FromResult(result);
        }
    }

    private sealed class FakeModRepository : IModRepository
    {
        private readonly Dictionary<long, Mod> _mods = [];
        private readonly Dictionary<long, ModStateSnapshot> _states = [];

        public void Add(Mod mod)
        {
            _mods[mod.Id] = mod;
            _states[mod.Id] = new ModStateSnapshot(
                mod.Id,
                SubscriptionState.Unknown,
                PlatformState.Unknown,
                FileState.Unknown,
                IntegrityState.Unknown,
                ProtectionState.Unprotected,
                UserManageState.Tracked,
                mod.FirstSeenAt);
        }

        public Task<long> UpsertAsync(Mod mod, CancellationToken cancellationToken = default)
        {
            Add(mod);
            return Task.FromResult(mod.Id);
        }

        public Task<Mod?> FindByWorkshopIdAsync(long appId, string workshopId, CancellationToken cancellationToken = default)
        {
            var found = _mods.Values.FirstOrDefault(mod => mod.AppId == appId && mod.WorkshopId == workshopId);
            return Task.FromResult(found);
        }

        public Task<IReadOnlyList<ModWithState>> ListAsync(int limit, CancellationToken cancellationToken = default)
        {
            IReadOnlyList<ModWithState> list = _mods.Values
                .OrderBy(mod => mod.Id)
                .Take(limit)
                .Select(mod => new ModWithState(mod, _states[mod.Id]))
                .ToList();
            return Task.FromResult(list);
        }

        public Task<ModStateSnapshot?> GetStateAsync(long modId, CancellationToken cancellationToken = default)
            => Task.FromResult(_states.GetValueOrDefault(modId));

        public Task SaveStateAsync(ModStateSnapshot state, CancellationToken cancellationToken = default)
        {
            _states[state.ModId] = state;
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task 判定下架的那次会触发自动备份一次()
    {
        var hook = new CountingHook();
        var (service, _, clock) = Build(1, hook, ProbeOutcome.NotAvailable, ProbeOutcome.NotAvailable);
        clock.UtcNow = new DateTimeOffset(2026, 12, 3, 10, 0, 0, TimeSpan.Zero);

        await service.RunAsync(10, TestContext.Current.CancellationToken);
        var callsBeforeDelisted = hook.Calls;

        clock.UtcNow = clock.UtcNow.AddHours(6).AddMinutes(1);
        var second = await service.RunAsync(10, TestContext.Current.CancellationToken);

        Assert.Equal(1, second.Delisted);
        Assert.Equal(0, callsBeforeDelisted);
        Assert.Equal(1, hook.Calls);
        Assert.Contains(second.Issues, issue => issue.Contains("已自动建立独立备份", StringComparison.Ordinal));
    }

    private sealed class CountingHook : Swg.Application.Probe.IDelistedBackupHook
    {
        public int Calls { get; private set; }

        public bool TryBackupOnDelisted(long modId, long appId, long workshopId, out string reason)
        {
            Calls++;
            reason = "测试钩子";
            return true;
        }
    }
}
