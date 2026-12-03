namespace Swg.Application.Abstractions;

public sealed record RestorePlanRecord(
    long Id,
    DateTimeOffset CreatedAt,
    string Mode,
    int TotalFiles,
    long TotalBytes,
    string Status,
    string PlanJson);

public sealed record RestoreItemRecord(
    long Id,
    long PlanId,
    long ModId,
    string SourceKind,
    string SourcePath,
    string TargetPath,
    int Priority,
    string Status,
    string? Error);

public interface IRestoreRepository
{
    Task<long> CreatePlanAsync(
        RestorePlanRecord plan,
        IReadOnlyList<RestoreItemRecord> items,
        CancellationToken cancellationToken = default);

    Task<RestorePlanRecord?> GetPlanAsync(long planId, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<RestoreItemRecord>> ListItemsAsync(long planId, CancellationToken cancellationToken = default);

    Task UpdateItemAsync(long itemId, string status, string? error, CancellationToken cancellationToken = default);

    Task UpdatePlanStatusAsync(long planId, string status, CancellationToken cancellationToken = default);
}
