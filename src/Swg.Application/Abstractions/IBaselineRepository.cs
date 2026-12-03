namespace Swg.Application.Abstractions;

public sealed record BaselineFileEntry(string RelativePath, string Sha256, long SizeBytes);

public sealed record BaselineRecord(long Id, string Version, DateTimeOffset CreatedAt, int ModCount, string? Note);

public interface IBaselineRepository
{
    Task<long> CreateAsync(string version, IReadOnlyList<(long ModId, BaselineFileEntry File)> files, string? note, CancellationToken cancellationToken);

    Task<IReadOnlyList<(long ModId, BaselineFileEntry File)>> ListLatestAsync(CancellationToken cancellationToken);

    Task<int> CountAsync(CancellationToken cancellationToken);
}
