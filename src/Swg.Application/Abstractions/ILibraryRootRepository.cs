namespace Swg.Application.Abstractions;

public sealed record LibraryRootRecord(long Id, string Path, bool Online, DateTimeOffset LastSeenAt);

/// <summary>Steam 库根目录登记。掉线的库保留记录并标 offline，不删（《02》多位置识别）。</summary>
public interface ILibraryRootRepository
{
    Task UpsertAsync(string path, bool online, DateTimeOffset seenAt, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<LibraryRootRecord>> ListAsync(CancellationToken cancellationToken = default);

    Task<long?> FindIdByPathAsync(string path, CancellationToken cancellationToken = default);
}
