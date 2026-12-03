namespace Swg.Application.Abstractions;

/// <summary>把一次扫描的开始与结束记进 scan_session，界面才有"扫描记录"可看。</summary>
public interface IScanSessionStore
{
    Task<long> StartAsync(string kind, DateTimeOffset startedAt, CancellationToken cancellationToken = default);

    Task FinishAsync(long sessionId, DateTimeOffset finishedAt, string status, int filesScanned, int issuesFound, string? error, CancellationToken cancellationToken = default)
        => FinishAsync(sessionId, finishedAt, status, filesScanned, issuesFound, error, [], cancellationToken);

    /// <summary>结束时把问题逐条落库；问题不是计数，要能回看原文。</summary>
    Task FinishAsync(long sessionId, DateTimeOffset finishedAt, string status, int filesScanned, int issuesFound, string? error, IReadOnlyList<string> issues, CancellationToken cancellationToken = default);
}
