using System.Globalization;
using System.IO;
using Microsoft.Data.Sqlite;
using Swg.Application.Abstractions;

namespace Swg.Infrastructure.Data;

/// <summary>
/// 用 SQLite 在线备份 API 把快照写回主库：不拷 -wal/-shm、不需要停库。
/// 顺序固定为 校验快照 → 备份当前库 → 覆盖主库 → 复验；任何一步失败都保留现有库。
/// </summary>
public sealed class SqliteDatabaseRestoreService(
    SwgDatabase database,
    IDatabaseBackupService backups,
    IClock clock,
    IAppLogger logger) : IDatabaseRestoreService
{
    public DatabaseRestoreResult Restore(string backupPath, string reason)
    {
        if (string.IsNullOrWhiteSpace(backupPath) || !File.Exists(backupPath))
        {
            return Fail(backupPath, null, 0, 0, "备份文件不存在");
        }

        var maxVersion = database.Migrations.Count == 0 ? 0 : database.Migrations.Max(entry => entry.Version);

        string[] tables;
        int sourceVersion;
        try
        {
            using var source = OpenReadOnly(backupPath);
            if (!IntegrityOk(source, out var integrity))
            {
                return Fail(backupPath, null, 0, 0, $"备份文件完整性检查未通过：{integrity}");
            }

            sourceVersion = ReadSchemaVersion(source);
            if (sourceVersion > maxVersion)
            {
                return Fail(backupPath, null, sourceVersion, 0,
                    $"备份来自更新的版本（schema {sourceVersion}），当前程序最高支持 {maxVersion}；请先升级程序");
            }

            tables = ReadTables(source);
            if (!tables.Contains("mod") || !tables.Contains("schema_version"))
            {
                return Fail(backupPath, null, sourceVersion, 0, "备份里没有模组档案表，拒绝恢复");
            }
        }
        catch (SqliteException ex)
        {
            logger.Error("db.restore", "读取备份文件失败", ex, new Dictionary<string, object?> { ["path"] = backupPath });
            return Fail(backupPath, null, 0, 0, "备份文件无法读取：" + ex.Message);
        }

        var preBackup = backups.Backup($"before-restore:{reason}");
        if (!preBackup.Success || preBackup.Path is null)
        {
            return Fail(backupPath, null, sourceVersion, 0, "恢复前备份当前库失败：" + preBackup.Error);
        }

        try
        {
            SqliteConnection.ClearAllPools();
            using var source = OpenReadOnly(backupPath);
            using var destination = database.Open();
            source.BackupDatabase(destination);
        }
        catch (SqliteException ex)
        {
            logger.Error("db.restore", "数据库恢复失败", ex, new Dictionary<string, object?>
            {
                ["path"] = backupPath,
                ["preRestore"] = preBackup.Path,
            });
            return Fail(backupPath, preBackup.Path, sourceVersion, 0, ex.Message);
        }

        // 复验：重新开连接，逐表比行数；不一致就明确报失败，不假装成功。
        string? mismatch = null;
        try
        {
            SqliteConnection.ClearAllPools();
            using var source = OpenReadOnly(backupPath);
            using var destination = database.Open();
            if (!IntegrityOk(destination, out var integrity))
            {
                mismatch = "恢复后完整性检查未通过：" + integrity;
            }
            else
            {
                foreach (var table in tables)
                {
                    var expected = CountRows(source, table);
                    var actual = CountRows(destination, table);
                    if (expected != actual)
                    {
                        mismatch = string.Create(CultureInfo.InvariantCulture,
                            $"表 {table} 行数不一致：备份 {expected} 行，恢复后 {actual} 行");
                        break;
                    }
                }
            }
        }
        catch (SqliteException ex)
        {
            mismatch = "恢复后复验失败：" + ex.Message;
        }

        Record(reason, backupPath, preBackup.Path, sourceVersion, mismatch is null, mismatch);

        if (mismatch is not null)
        {
            logger.Error("db.restore", "数据库恢复复验未通过", null, new Dictionary<string, object?>
            {
                ["path"] = backupPath,
                ["note"] = mismatch,
            });
            return Fail(backupPath, preBackup.Path, sourceVersion, 0, mismatch);
        }

        logger.Info("db.restore", "数据库恢复完成", new Dictionary<string, object?>
        {
            ["path"] = backupPath,
            ["preRestore"] = preBackup.Path,
            ["schema"] = sourceVersion,
            ["tables"] = tables.Length,
        });

        return new DatabaseRestoreResult(true, backupPath, preBackup.Path, sourceVersion, tables.Length, null);
    }

    private DatabaseRestoreResult Fail(string? path, string? preBackup, int sourceVersion, int tables, string error)
        => new(false, path, preBackup, sourceVersion, tables, error);

    private static SqliteConnection OpenReadOnly(string path)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false,
        }.ToString());
        connection.Open();
        return connection;
    }

    private static bool IntegrityOk(SqliteConnection connection, out string result)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA integrity_check;";
        result = command.ExecuteScalar() as string ?? "(无返回)";
        return string.Equals(result, "ok", StringComparison.OrdinalIgnoreCase);
    }

    private static int ReadSchemaVersion(SqliteConnection connection)
    {
        try
        {
            using var command = connection.CreateCommand();
            command.CommandText = "SELECT COALESCE(MAX(version), 0) FROM schema_version;";
            return Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture);
        }
        catch (SqliteException)
        {
            return 0;
        }
    }

    private static string[] ReadTables(SqliteConnection connection)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%' ORDER BY name;";
        using var reader = command.ExecuteReader();
        var tables = new List<string>();
        while (reader.Read())
        {
            tables.Add(reader.GetString(0));
        }

        return [.. tables];
    }

    private static long CountRows(SqliteConnection connection, string table)
    {
        using var command = connection.CreateCommand();
        command.CommandText = $"SELECT COUNT(*) FROM \"{table.Replace("\"", "\"\"", StringComparison.Ordinal)}\";";
        return Convert.ToInt64(command.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    private void Record(string reason, string path, string preRestore, int schemaVersion, bool ok, string? note)
    {
        try
        {
            database.WriteAsync(async (connection, transaction, token) =>
            {
                await using var command = connection.CreateCommand();
                command.Transaction = transaction;
                command.CommandText = """
                    INSERT INTO db_backup(created_at, path, reason, size_bytes, schema_version, verify_result, note)
                    VALUES ($at, $path, $reason, $size, $schema, $result, $note);
                    """;
                command.Parameters.AddWithValue("$at", SqliteText.Utc(clock.UtcNow));
                command.Parameters.AddWithValue("$path", path);
                command.Parameters.AddWithValue("$reason", $"restore:{reason}");
                command.Parameters.AddWithValue("$size", new FileInfo(path).Length);
                command.Parameters.AddWithValue("$schema", schemaVersion.ToString(CultureInfo.InvariantCulture));
                command.Parameters.AddWithValue("$result", ok ? "ok" : "failed");
                command.Parameters.AddWithValue("$note", (object?)($"恢复前备份：{preRestore}" + (note is null ? string.Empty : $"；{note}")) ?? DBNull.Value);
                await command.ExecuteNonQueryAsync(token).ConfigureAwait(false);
                return true;
            }).GetAwaiter().GetResult();
        }
        catch (SqliteException ex)
        {
            // 记账失败不影响恢复结论，但必须留痕。
            logger.Warn("db.restore", "恢复记录写入失败：" + ex.Message);
        }
    }
}
