namespace Swg.Application.Abstractions;

/// <summary>模组的停用/删除状态。停用是移动，可还原；删除是移除，只能靠重新下载。</summary>
public enum ModCleanupState
{
    /// <summary>已停用：目录被移到隔离区，工坊目录里不再有这份内容。</summary>
    Isolated = 0,

    /// <summary>已删除：工坊目录和隔离区里都没有了。</summary>
    Deleted = 1,

    /// <summary>已放回：用户把隔离的副本又移回了工坊目录。</summary>
    Resumed = 2,
}

/// <summary>一次停用/删除操作的记录。用于界面显示"现在是什么状态"以及还原。</summary>
public sealed record ModCleanupRecord(
    long Id,
    long ModId,
    long AppId,
    string WorkshopId,
    string OriginalPath,
    string IsolatedPath,
    ModCleanupState State,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt);

public interface IModCleanupRepository
{
    Task<long> AddAsync(ModCleanupRecord record, CancellationToken cancellationToken);

    Task<IReadOnlyList<ModCleanupRecord>> ListByModAsync(long modId, CancellationToken cancellationToken);

    /// <summary>取这个模组最近一条"已停用"记录（用于还原）。</summary>
    Task<ModCleanupRecord?> FindIsolatedAsync(long modId, CancellationToken cancellationToken);

    Task UpdateStateAsync(long id, ModCleanupState state, DateTimeOffset updatedAt, CancellationToken cancellationToken);
}
