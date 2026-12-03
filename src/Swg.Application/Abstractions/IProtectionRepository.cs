namespace Swg.Application.Abstractions;

public sealed record ProtectionRecord(
    long Id,
    long ModId,
    string Kind,
    string Root,
    string RelativePath,
    long? SizeBytes,
    int? FileCount,
    string? Sha256Manifest,
    DateTimeOffset? VerifiedAt,
    string VerifyState,
    DateTimeOffset? VerifyFailedAt,
    string? VerifyReason,
    DateTimeOffset CreatedAt);

public interface IProtectionRepository
{
    Task<long> AddAsync(ProtectionRecord record, CancellationToken cancellationToken);

    Task<IReadOnlyList<ProtectionRecord>> ListByModAsync(long modId, CancellationToken cancellationToken);

    Task<bool> ExistsAsync(long modId, string kind, string relativePath, CancellationToken cancellationToken);

    /// <summary>更新校验结论。只改 verify_* 三列，不动 root/rel_path/created_at。</summary>
    Task UpdateVerifyAsync(long id, string verifyState, DateTimeOffset? failedAt, string? reason, CancellationToken cancellationToken);
}
