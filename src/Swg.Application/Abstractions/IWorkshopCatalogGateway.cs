namespace Swg.Application.Abstractions;

public enum CatalogOutcome
{
    Found = 0,
    NotFound = 1,
    RateLimited = 2,
    NetworkError = 3,
    ParseError = 4,
}

/// <summary>一条工坊公开信息。Title/PreviewUrl 可能为空，Outcome 说明为什么。</summary>
public sealed record CatalogEntry(
    long WorkshopId,
    CatalogOutcome Outcome,
    string? Title = null,
    string? PreviewUrl = null,
    bool? Banned = null,
    int? Visibility = null,
    long? Subscriptions = null,
    string? Detail = null);

public sealed record CatalogBatch(IReadOnlyList<CatalogEntry> Entries, string? Error = null);

/// <summary>向 Steam 查工坊条目公开信息（只读、不需要登录）。</summary>
public interface IWorkshopCatalogGateway
{
    Task<CatalogBatch> LookupAsync(IReadOnlyList<long> workshopIds, CancellationToken cancellationToken = default);
}
