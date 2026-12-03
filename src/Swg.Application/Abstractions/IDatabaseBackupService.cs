namespace Swg.Application.Abstractions;

/// <summary>
/// 数据库自备份。备份失败要说清原因，不伪造一份“看起来成功”的文件。
/// </summary>
public interface IDatabaseBackupService
{
    /// <summary>用 VACUUM INTO 做一致性快照，落在 &lt;dataRoot&gt;/backups/db 下。</summary>
    DatabaseBackupResult Backup(string reason);
}

/// <summary>一次备份的结果；Success 为 false 时 Error 必须非空。</summary>
public sealed record DatabaseBackupResult(bool Success, string? Path, long SizeBytes, string? Error);
