namespace Swg.Application.Abstractions;

public sealed record CatalogRecord(
    long WorkshopId,
    long? AppId,
    CatalogOutcome Outcome,
    string? Title,
    string? PreviewUrl,
    bool? Banned,
    int? Visibility,
    long? Subscriptions,
    DateTimeOffset CheckedAt,
    string? Detail);

public interface IWorkshopCatalogRepository
{
    Task UpsertManyAsync(long appId, IReadOnlyList<CatalogEntry> entries, DateTimeOffset checkedAt, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<CatalogRecord>> ListAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<long>> ListStaleAsync(TimeSpan maxAge, DateTimeOffset now, int limit, CancellationToken cancellationToken = default);
}
