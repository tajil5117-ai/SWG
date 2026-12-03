namespace Swg.Application.Abstractions;

/// <summary>
/// 数据库备份恢复（REQ-09）。恢复前必须先给当前库留一份备份；校验不过就不动现有库。
/// </summary>
public interface IDatabaseRestoreService
{
    /// <summary>
    /// 用 <c>--db-backup</c> 产出的快照覆盖当前库。
    /// 顺序固定：校验快照 → 备份当前库 → 覆盖 → 复验；任一步失败都保留现有库。
    /// </summary>
    /// <param name="backupPath">要恢复的备份文件（单个 .db）。</param>
    /// <param name="reason">写进 db_backup 的原因，便于事后追溯。</param>
    DatabaseRestoreResult Restore(string backupPath, string reason);
}

/// <summary>一次数据库恢复的结果；Success 为 false 时 Error 必须非空，且现有库保持原样。</summary>
public sealed record DatabaseRestoreResult(
    bool Success,
    string? RestoredFrom,
    string? PreRestoreBackup,
    int SourceSchemaVersion,
    int Tables,
    string? Error);
