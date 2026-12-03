using Swg.Application.Abstractions;
using Swg.Domain.Model;

namespace Swg.Application.Probe;

/// <summary>一次平台检查的汇总，用于界面与日志；不承担任何文件操作。</summary>
public sealed record PlatformCheckSummary(
    int Candidates,
    int Probed,
    int SkippedByInterval,
    int Delisted,
    int Suspected,
    int StillAvailable,
    int Unknown,
    IReadOnlyList<string> Issues,
    TimeSpan Duration);

/// <summary>
/// 平台状态检查（《03 自动监控与扫描规范》§二/§七，《06 技术架构》§8.3）。
///
/// 硬规则：
/// 1. 只有 Available / NotAvailable 能作为证据；超时、网络错误、解析失败、被拒绝一律记 unknown。
/// 2. 判定"已下架"需要**两次有效 NotAvailable 证据**，且两次间隔 ≥ 6 小时。
/// 3. 单次 NotAvailable 只能标 delisted_suspected，不得直接判定下架。
/// 4. 同一物件两次探测之间至少间隔 6 小时；不够就跳过，不硬刷。
/// 5. 单次检查有条数上限，按"最久没查过"的顺序取，剩下的下次继续。
/// 6. 只写 platform 这一个维度，不碰订阅、文件、完整性、保护、用户管理。
/// </summary>
public sealed class PlatformCheckService
{
    private readonly IWorkshopProbeGateway _gateway;
    private readonly IWorkshopProbeRepository _probes;
    private readonly IModRepository _mods;
    private readonly IClock _clock;
    private readonly IAppLogger _logger;
    private readonly TimeSpan _requestSpacing;
    private readonly IDelistedBackupHook? _backupHook;

    public PlatformCheckService(
        IWorkshopProbeGateway gateway,
        IWorkshopProbeRepository probes,
        IModRepository mods,
        IClock clock,
        IAppLogger logger,
        TimeSpan? requestSpacing = null,
        IDelistedBackupHook? backupHook = null)
    {
        _requestSpacing = requestSpacing ?? RequestSpacing;
        _backupHook = backupHook;
        _gateway = gateway;
        _probes = probes;
        _mods = mods;
        _clock = clock;
        _logger = logger;
    }

    /// <summary>两次有效证据之间的最小间隔；不足不算"双重证据"。</summary>
    public static readonly TimeSpan EvidenceInterval = TimeSpan.FromHours(6);

    /// <summary>同一物件两次探测之间的最小间隔，避免对同一页面反复请求。</summary>
    public static readonly TimeSpan ProbeInterval = TimeSpan.FromHours(6);

    /// <summary>逐条探测之间的最小间隔，避免给对方站点压力。</summary>
    public static readonly TimeSpan RequestSpacing = TimeSpan.FromSeconds(2);

    public async Task<PlatformCheckSummary> RunAsync(
        int maxProbes,
        CancellationToken cancellationToken = default)
    {
        var started = _clock.UtcNow;
        var issues = new List<string>();
        var all = await _mods.ListAsync(5000, cancellationToken).ConfigureAwait(false);

        var pending = new List<(ModWithState Entry, long AppId, long WorkshopId, DateTimeOffset? LastProbed)>();
        foreach (var entry in all)
        {
            if (entry.Mod.AppId is not { } appId
                || !long.TryParse(entry.Mod.WorkshopId, out var workshopId))
            {
                continue;
            }

            var recent = await _probes
                .ListRecentAsync(appId, workshopId, 1, cancellationToken)
                .ConfigureAwait(false);
            pending.Add((entry, appId, workshopId, recent.Count == 0 ? null : recent[0].CheckedAt));
        }

        // 最久没查过的排前面；从没查过的排最前。
        var ordered = pending
            .OrderBy(item => item.LastProbed ?? DateTimeOffset.MinValue)
            .ToList();

        var candidates = ordered.Count;
        var skipped = 0;
        var probed = 0;
        var delisted = 0;
        var suspected = 0;
        var available = 0;
        var unknown = 0;

        foreach (var item in ordered)
        {
            if (probed >= maxProbes)
            {
                break;
            }

            if (item.LastProbed is { } lastProbed && _clock.UtcNow - lastProbed < ProbeInterval)
            {
                skipped++;
                continue;
            }

            if (probed > 0)
            {
                await Task.Delay(_requestSpacing, cancellationToken).ConfigureAwait(false);
            }

            var result = _gateway.Probe(item.AppId, item.WorkshopId, cancellationToken);
            probed++;

            var checkedAt = _clock.UtcNow;
            await _probes
                .AddAsync(
                    new WorkshopProbeRecord(
                        item.AppId,
                        item.WorkshopId,
                        checkedAt,
                        result.Outcome.ToString(),
                        result.HttpStatus,
                        result.IsEvidence,
                        result.Note),
                    cancellationToken)
                .ConfigureAwait(false);

            var state = await DecideAsync(item.AppId, item.WorkshopId, checkedAt, cancellationToken)
                .ConfigureAwait(false);

            switch (state)
            {
                case PlatformState.Delisted:
                    delisted++;
                    break;
                case PlatformState.DelistedSuspected:
                    suspected++;
                    break;
                case PlatformState.Available:
                    available++;
                    break;
                default:
                    unknown++;
                    break;
            }

            if (result.Outcome is not (ProbeOutcome.Available or ProbeOutcome.NotAvailable))
            {
                issues.Add($"{item.AppId}/{item.WorkshopId} → {result.Outcome}"
                           + (result.HttpStatus is { } status ? $" (HTTP {status})" : string.Empty)
                           + (result.Note is { } note ? $"：{note}" : string.Empty));
            }

            var before = item.Entry.State?.Platform;
            await WritePlatformStateAsync(item.Entry.Mod.Id, state, cancellationToken).ConfigureAwait(false);

            // 只在"第一次确认下架"时触发一次自动备份；重复确认不重复建（钩子内部还会再查一次）。
            if (state == PlatformState.Delisted && before != PlatformState.Delisted && _backupHook is not null)
            {
                if (_backupHook.TryBackupOnDelisted(item.Entry.Mod.Id, item.AppId, item.WorkshopId, out var reason))
                {
                    issues.Add($"{item.AppId}/{item.WorkshopId} 已自动建立独立备份");
                }
                else
                {
                    issues.Add($"{item.AppId}/{item.WorkshopId} 未建立自动备份：{reason}");
                }
            }
        }

        var summary = new PlatformCheckSummary(
            candidates,
            probed,
            skipped,
            delisted,
            suspected,
            available,
            unknown,
            issues,
            _clock.UtcNow - started);

        _logger.Info("platform.check", "平台状态检查完成", new Dictionary<string, object?>
        {
            ["candidates"] = candidates,
            ["probed"] = probed,
            ["skippedByInterval"] = skipped,
            ["delisted"] = delisted,
            ["suspected"] = suspected,
            ["available"] = available,
            ["unknown"] = unknown,
        });

        return summary;
    }

    /// <summary>
    /// 根据最近的有效证据判断平台维度。判 delisted 必须满足"两次有效 NotAvailable 且间隔 ≥ 6h"。
    /// </summary>
    private async Task<PlatformState> DecideAsync(
        long appId,
        long workshopId,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var recent = await _probes
            .ListRecentAsync(appId, workshopId, 20, cancellationToken)
            .ConfigureAwait(false);

        if (recent.Count == 0)
        {
            return PlatformState.Unknown;
        }

        var latest = recent[0];
        if (!latest.IsValidEvidence)
        {
            // 最新一次没拿到确定答案：保持未知，但不清掉之前已经成立的下架判定。
            var previouslyDelisted = HasDoubleEvidence(recent);
            return previouslyDelisted ? PlatformState.Delisted : PlatformState.Unknown;
        }

        if (latest.Outcome == nameof(ProbeOutcome.Available))
        {
            return PlatformState.Available;
        }

        return HasDoubleEvidence(recent) ? PlatformState.Delisted : PlatformState.DelistedSuspected;
    }

    private static bool HasDoubleEvidence(IReadOnlyList<WorkshopProbeRecord> recentNewestFirst)
    {
        DateTimeOffset? first = null;
        foreach (var record in recentNewestFirst)
        {
            if (!record.IsValidEvidence)
            {
                continue;
            }

            if (record.Outcome == nameof(ProbeOutcome.Available))
            {
                // 中间出现"存在"的有效证据，说明之前的下架判断作废。
                return false;
            }

            if (record.Outcome != nameof(ProbeOutcome.NotAvailable))
            {
                continue;
            }

            if (first is null)
            {
                first = record.CheckedAt;
                continue;
            }

            if (first.Value - record.CheckedAt >= EvidenceInterval)
            {
                return true;
            }
        }

        return false;
    }

    private async Task WritePlatformStateAsync(long modId, PlatformState state, CancellationToken cancellationToken)
    {
        var current = await _mods.GetStateAsync(modId, cancellationToken).ConfigureAwait(false);
        var snapshot = new ModStateSnapshot(
            modId,
            current?.Subscription ?? SubscriptionState.Unknown,
            state,
            current?.File ?? FileState.Unknown,
            current?.Integrity ?? IntegrityState.Unknown,
            current?.Protection ?? ProtectionState.Unknown,
            current?.UserManage ?? UserManageState.Tracked,
            _clock.UtcNow);
        await _mods.SaveStateAsync(snapshot, cancellationToken).ConfigureAwait(false);
    }
}
