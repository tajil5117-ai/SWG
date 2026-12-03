namespace Swg.Application.Abstractions;

/// <summary>一条平台探测记录（对应 `workshop_probe` 表）。</summary>
public sealed record WorkshopProbeRecord(
    long AppId,
    long WorkshopId,
    DateTimeOffset CheckedAt,
    string Outcome,
    int? HttpStatus,
    bool IsValidEvidence,
    string? Note);

public interface IWorkshopProbeRepository
{
    Task AddAsync(WorkshopProbeRecord record, CancellationToken cancellationToken = default);

    /// <summary>按时间倒序取该目标最近的探测记录。</summary>
    Task<IReadOnlyList<WorkshopProbeRecord>> ListRecentAsync(
        long appId,
        long workshopId,
        int limit,
        CancellationToken cancellationToken = default);
}
