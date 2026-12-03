using Swg.Domain.Model;

namespace Swg.Application.Abstractions;

/// <summary>界面读数据用的一行：六维状态各自独立，禁止合成"健康度"。</summary>
public sealed record ModRow(
    long Id,
    long? AppId,
    string? WorkshopId,
    string Name,
    string? Author,
    SubscriptionState Subscription,
    PlatformState Platform,
    FileState File,
    IntegrityState Integrity,
    ProtectionState Protection,
    UserManageState UserManage,
    int CopyCount);

/// <summary>总览页顶部的计数。每个数字都能追到具体是哪几行。</summary>
public sealed record LibraryStats(
    int ModCount,
    int Subscribed,
    int UnknownSubscription,
    int MissingFiles,
    int Protected,
    int VerifiedBackups,
    int NeedsAttention,
    int FailedProtection);

public sealed record RecentOperation(
    DateTimeOffset At,
    string Category,
    string Action,
    string? Target,
    string Result,
    string RiskLevel);

/// <summary>只读查询：界面拿数据走这里，不直接写 SQL。</summary>
public interface ILibraryQuery
{
    Task<LibraryStats> GetStatsAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ModRow>> ListModsAsync(int limit, int offset, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ModRow>> ListAttentionAsync(int limit, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<RecentOperation>> ListRecentOperationsAsync(int limit, CancellationToken cancellationToken = default);
}
