using System.Globalization;
using Microsoft.Data.Sqlite;
using Swg.Application.Abstractions;

namespace Swg.Infrastructure.Data;

/// <summary>
/// 用 SQLite 的 VACUUM INTO 做在线备份：不拷 -wal/-shm、不需要停库，得到的是单文件一致快照。
/// </summary>
public sealed class SqliteDatabaseBackupService(SwgDatabase database, IClock clock, IAppLogger logger) : IDatabaseBackupService
{
    public DatabaseBackupResult Backup(string reason)
    {
        var target = Path.Combine(database.Options.Directory, "backups", "db");
        try
        {
            Directory.CreateDirectory(target);
            var stamp = clock.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            var path = Path.Combine(target, $"swg-{stamp}.db");

            // 同一秒内连备两次（例如“先备份再恢复”的自动备份）不能撞名，VACUUM INTO 不允许覆盖已有文件。
            for (var suffix = 2; File.Exists(path); suffix++)
            {
                path = Path.Combine(target, $"swg-{stamp}-{suffix}.db");
            }

            using (var connection = database.Open())
            using (var command = connection.CreateCommand())
            {
                command.CommandText = "VACUUM INTO $target;";
                command.Parameters.AddWithValue("$target", path);
                command.ExecuteNonQuery();
            }

            var size = new FileInfo(path).Length;
            Record(reason, path, size);
            logger.Info("db.backup", "数据库备份完成", new Dictionary<string, object?> { ["path"] = path, ["size"] = size });
            return new DatabaseBackupResult(true, path, size, null);
        }
        catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException)
        {
            logger.Error("db.backup", "数据库备份失败", ex, new Dictionary<string, object?> { ["reason"] = reason });
            return new DatabaseBackupResult(false, null, 0, ex.Message);
        }
    }

    private void Record(string reason, string path, long size)
    {
        database.WriteAsync(async (connection, transaction, token) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                INSERT INTO db_backup(created_at, path, reason, size_bytes, schema_version, verify_result, note)
                VALUES ($at, $path, $reason, $size, $schema, 'ok', NULL);
                """;
            command.Parameters.AddWithValue("$at", SqliteText.Utc(clock.UtcNow));
            command.Parameters.AddWithValue("$path", path);
            command.Parameters.AddWithValue("$reason", reason);
            command.Parameters.AddWithValue("$size", size);
            command.Parameters.AddWithValue("$schema", database.SchemaVersion.ToString(CultureInfo.InvariantCulture));
            await command.ExecuteNonQueryAsync(token).ConfigureAwait(false);
            return true;
        }).GetAwaiter().GetResult();
    }
}
