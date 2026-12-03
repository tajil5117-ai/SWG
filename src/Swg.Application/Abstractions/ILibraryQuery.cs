using Swg.Domain.Model;

namespace Swg.Application.Abstractions;

/// <summary>界面读数据用的一行：六维状态各自独立，禁止合成"健康度"。</summary>
public sealed record ModRow(
    long Id,
    long? AppId,
    string? WorkshopId,
    string Name,
    string? DisplayName,
    string? UserDisplayName,
    string? IconPath,
    string? CatalogTitle,
    string? CatalogOutcome,
    int? CatalogVisibility,
    bool? CatalogBanned,
    string? Author,
    SubscriptionState Subscription,
    PlatformState Platform,
    FileState File,
    IntegrityState Integrity,
    ProtectionState Protection,
    UserManageState UserManage,
    int CopyCount,
    string? GameName);

/// <summary>总览页顶部的计数。每个数字都能追到具体是哪几行。</summary>
public sealed record LibraryStats(
    int ModCount,
    int Subscribed,
    int UnknownSubscription,
    int MissingFiles,
    int Protected,
    int VerifiedBackups,
    int NeedsAttention,
    int FailedProtection,
    int GameCount);

public sealed record RecentOperation(
    DateTimeOffset At,
    string Category,
    string Action,
    string? Target,
    string Result,
    string RiskLevel);

/// <summary>一条保护记录（kind = hard_link 或 independent）。</summary>
public sealed record ProtectionRow(
    long Id,
    long ModId,
    string ModName,
    string Kind,
    string? Root,
    string? RelativePath,
    int? FileCount,
    long? SizeBytes,
    string VerifyState,
    DateTimeOffset? VerifiedAt,
    DateTimeOffset CreatedAt);

/// <summary>恢复中心用的一份已验证独立备份。</summary>
public sealed record BackupRow(
    long Id,
    long ModId,
    string ModName,
    long? AppId,
    string? WorkshopId,
    string Root,
    long? SizeBytes,
    int? FileCount,
    string VerifyState,
    DateTimeOffset? VerifiedAt,
    DateTimeOffset CreatedAt,
    string? ManifestSha256);

/// <summary>一份备份里单个文件的记录（来自 manifest.json）。</summary>
public sealed record BackupFileRow(string RelativePath, string Sha256);

/// <summary>恢复计划的一行。</summary>
public sealed record RestorePlanRow(
    long Id,
    DateTimeOffset CreatedAt,
    string Mode,
    int TotalFiles,
    long TotalBytes,
    string Status);

/// <summary>扫描记录的一行。</summary>
public sealed record ScanSessionRow(
    long Id,
    DateTimeOffset StartedAt,
    DateTimeOffset? FinishedAt,
    string Kind,
    string Status,
    int FilesScanned,
    int IssuesFound,
    string? Error);

/// <summary>一次扫描发现的一条问题。</summary>
public sealed record ScanIssueRow(long Id, string Severity, string Dimension, string Title, string? Detail);

/// <summary>设置页要展示的运行时事实，全部来自真实配置，不猜。</summary>
public sealed record RuntimeInfo(
    string Version,
    string DataRoot,
    string DatabasePath,
    string LogDirectory,
    int ProbeMinIntervalSeconds,
    int MaxProbesPerScan,
    int EvidenceIntervalHours,
    string Theme);

/// <summary>只读查询：界面拿数据走这里，不直接写 SQL。</summary>
/// <summary>游戏页一行：装没装、几个模组、其中多少已保护、多少有备份、多少要关注。</summary>
public sealed record GameRow(
    long AppId,
    string Name,
    long ModCount,
    long ProtectedCount,
    long BackupCount,
    long AttentionCount,
    long? SizeBytes,
    long? PlaytimeMinutes,
    DateTimeOffset? LastPlayed,
    string? CoverPath);

/// <summary>一个模组展开后的明细：本地副本、保护记录、操作记录。全部只读。</summary>
public sealed record ModCopyRow(string LibraryPath, string RelativePath, long SizeBytes, DateTimeOffset LastSeenAt);

public sealed record ModProtectionRow(string Kind, string Root, string RelativePath, int? FileCount, long? SizeBytes, string VerifyState, DateTimeOffset CreatedAt);

public sealed record ModDetail(
    IReadOnlyList<ModCopyRow> Copies,
    IReadOnlyList<ModProtectionRow> Protections,
    IReadOnlyList<RecentOperation> Operations);

public sealed record RestoreItemRow(long Id, long PlanId, long ModId, string SourceKind, string SourcePath, string TargetPath, int Priority, string Status, string? Error);

public interface ILibraryQuery
{
    Task<LibraryStats> GetStatsAsync(CancellationToken cancellationToken = default);

    Task<IReadOnlyList<GameRow>> ListGamesAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<ModRow>> ListModsAsync(int limit, int offset, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ModRow>> ListAttentionAsync(int limit, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<RecentOperation>> ListRecentOperationsAsync(int limit, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ProtectionRow>> ListProtectionAsync(int limit, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<BackupRow>> ListBackupsAsync(int limit, CancellationToken cancellationToken = default);

    /// <summary>读一份备份的 manifest.json；文件不在就返回空表，不抛异常冒充成功。</summary>
    Task<IReadOnlyList<BackupFileRow>> ListBackupFilesAsync(string root, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<RestorePlanRow>> ListRestorePlansAsync(int limit, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ScanSessionRow>> ListScanSessionsAsync(int limit, CancellationToken cancellationToken = default);

    /// <summary>某次扫描发现的问题；sessionId 传 0 表示最近一次。</summary>
    Task<IReadOnlyList<ScanIssueRow>> ListScanIssuesAsync(long sessionId, int limit, CancellationToken cancellationToken = default);

    Task<ModDetail> GetModDetailAsync(long modId, string? workshopId, CancellationToken cancellationToken = default);

    /// <summary>某个模组自己的备份（含未通过校验的），恢复向导用来列“可选来源”。</summary>
    Task<IReadOnlyList<BackupRow>> ListBackupSourcesAsync(long modId, CancellationToken cancellationToken = default);

    /// <summary>某个恢复计划的逐文件明细（相对路径、目标路径、状态）。</summary>
    Task<IReadOnlyList<RestoreItemRow>> ListRestoreItemsAsync(long planId, CancellationToken cancellationToken = default);

    /// <summary>某个模组当前的六维状态，恢复结果页用来把“恢复成功”和“保护状态”分开显示。</summary>
    Task<ModRow?> FindModAsync(long modId, CancellationToken cancellationToken = default);
}
