using System.IO;
using System.Text.Json;
using Swg.Application.Abstractions;
using Swg.Domain.Model;

namespace Swg.Infrastructure.Data.Queries;

/// <summary>资料库只读查询。全部参数化 SQL，六维状态逐列读出，不做合并。</summary>
public sealed class SqliteLibraryQuery(SwgDatabase database, IGameCoverResolver? covers = null)
    : ILibraryQuery, IMissingIconSource
{
    private const string RowColumns = """
        m.id, m.app_id, m.workshop_id, m.name, m.display_name, m.user_display_name, m.icon_path,
        (SELECT c.title FROM workshop_catalog c WHERE c.workshop_id = CAST(m.workshop_id AS INTEGER)),
        (SELECT c.outcome FROM workshop_catalog c WHERE c.workshop_id = CAST(m.workshop_id AS INTEGER)),
        (SELECT c.visibility FROM workshop_catalog c WHERE c.workshop_id = CAST(m.workshop_id AS INTEGER)),
        (SELECT c.banned FROM workshop_catalog c WHERE c.workshop_id = CAST(m.workshop_id AS INTEGER)),
        m.author,
        COALESCE(s.subscription, 'unknown'), COALESCE(s.platform, 'unknown'),
        COALESCE(s.file, 'unknown'), COALESCE(s.integrity, 'unknown'),
        COALESCE(s.protection, 'unprotected'), COALESCE(s.user_manage, 'tracked'),
        (SELECT COUNT(1) FROM mod_copy c WHERE c.mod_id = m.id),
        (SELECT g.name FROM game g WHERE g.app_id = m.app_id)
        """;

    public Task<LibraryStats> GetStatsAsync(CancellationToken cancellationToken = default)
        => database.WriteAsync(async (connection, transaction, token) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                SELECT
                    (SELECT COUNT(1) FROM mod),
                    (SELECT COUNT(1) FROM mod_state WHERE subscription = 'subscribed'),
                    (SELECT COUNT(1) FROM mod_state WHERE subscription = 'unknown'),
                    (SELECT COUNT(1) FROM mod_state WHERE file = 'missing'),
                    (SELECT COUNT(1) FROM mod_state WHERE protection = 'protected_link'),
                    (SELECT COUNT(DISTINCT mod_id) FROM protection_backup
                        WHERE kind = 'independent' AND verify_state = 'verified'),
                    (SELECT COUNT(1) FROM mod_state
                        WHERE platform IN ('delisted', 'delisted_suspected')
                           OR file = 'missing' OR integrity = 'modified' OR protection = 'failed'),
                    (SELECT COUNT(1) FROM mod_state WHERE protection = 'failed'),
                    (SELECT COUNT(1) FROM game);
                """;

            await using var reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false);
            await reader.ReadAsync(token).ConfigureAwait(false);

            return new LibraryStats(
                reader.GetInt32(0),
                reader.GetInt32(1),
                reader.GetInt32(2),
                reader.GetInt32(3),
                reader.GetInt32(4),
                reader.GetInt32(5),
                reader.GetInt32(6),
                reader.GetInt32(7),
                reader.GetInt32(8));
        }, cancellationToken);

    public Task<IReadOnlyList<GameRow>> ListGamesAsync(CancellationToken cancellationToken)
        => database.WriteAsync<IReadOnlyList<GameRow>>(async (connection, transaction, token) =>
        {
            var list = new List<GameRow>();
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                SELECT g.app_id,
                       g.name,
                       g.size_bytes,
                       g.playtime_minutes,
                       g.last_played,
                       g.cover_path,
                       g.library_path,
                       COUNT(m.id) AS mod_count,
                       COALESCE(SUM(CASE WHEN s.protection = 'protected_link' THEN 1 ELSE 0 END), 0) AS protected_count,
                       COALESCE((SELECT COUNT(*) FROM protection_backup pb
                                 JOIN mod bm ON bm.id = pb.mod_id
                                 WHERE bm.app_id = g.app_id AND pb.kind = 'independent' AND pb.verify_state = 'verified'), 0) AS backup_count,
                       COALESCE(SUM(CASE WHEN s.platform IN ('delisted', 'delisted_suspected')
                                          OR s.file = 'missing'
                                          OR s.integrity = 'modified'
                                          OR s.protection = 'failed' THEN 1 ELSE 0 END), 0) AS attention_count
                FROM game g
                LEFT JOIN mod m ON m.app_id = g.app_id
                LEFT JOIN mod_state s ON s.mod_id = m.id
                GROUP BY g.app_id, g.name
                ORDER BY mod_count DESC, g.name;
                """;
            var patches = new List<(long AppId, string Path)>();
            using var reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false);
            while (await reader.ReadAsync(token).ConfigureAwait(false))
            {
                var appId = reader.GetInt64(0);
                var libraryPath = reader.IsDBNull(6) ? null : reader.GetString(6);
                var coverPath = reader.IsDBNull(5) ? null : reader.GetString(5);

                // 老版本把封面记成“缓存目录顶层那张小图”，或者根本没记。这里补一次：
                // 路径不存在或为空就问解析器要，拿到了顺手写回库，下次直接命中。
                // 老记录里可能存着缓存顶层的 658 字节占位图：文件在、但图是坏的，同样要重找。
                var coverUsable = !string.IsNullOrWhiteSpace(coverPath)
                    && File.Exists(coverPath)
                    && new FileInfo(coverPath).Length >= 4096;

                if (covers is not null && !coverUsable)
                {
                    var resolved = covers.Resolve(appId, libraryPath);
                    if (!string.IsNullOrWhiteSpace(resolved))
                    {
                        coverPath = resolved;
                        patches.Add((appId, resolved));
                    }
                }

                list.Add(new GameRow(
                    reader.GetInt64(0),
                    reader.GetString(1),
                    reader.GetInt64(7),
                    reader.GetInt64(8),
                    reader.GetInt64(9),
                    reader.GetInt64(10),
                    reader.IsDBNull(2) ? null : reader.GetInt64(2),
                    reader.IsDBNull(3) ? null : reader.GetInt64(3),
                    reader.IsDBNull(4) ? null : DateTimeOffset.Parse(reader.GetString(4), System.Globalization.CultureInfo.InvariantCulture),
                    coverPath));
            }

            foreach (var patch in patches)
            {
                await using var update = connection.CreateCommand();
                update.Transaction = transaction;
                update.CommandText = "UPDATE game SET cover_path = $path WHERE app_id = $app;";
                update.Parameters.AddWithValue("$path", patch.Path);
                update.Parameters.AddWithValue("$app", patch.AppId);
                await update.ExecuteNonQueryAsync(token).ConfigureAwait(false);
            }

            return list;
        }, cancellationToken);

    public Task<IReadOnlyList<ModRow>> ListModsAsync(int limit, int offset, CancellationToken cancellationToken = default)
        => database.WriteAsync<IReadOnlyList<ModRow>>(async (connection, transaction, token) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = $"""
                SELECT {RowColumns}
                FROM mod m LEFT JOIN mod_state s ON s.mod_id = m.id
                ORDER BY m.name COLLATE NOCASE
                LIMIT $limit OFFSET $offset;
                """;
            command.Parameters.AddWithValue("$limit", limit);
            command.Parameters.AddWithValue("$offset", offset);
            return await ReadRowsAsync(command, token).ConfigureAwait(false);
        }, cancellationToken);

    public Task<IReadOnlyList<ModRow>> ListAttentionAsync(int limit, CancellationToken cancellationToken = default)
        => database.WriteAsync<IReadOnlyList<ModRow>>(async (connection, transaction, token) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = $"""
                SELECT {RowColumns}
                FROM mod m LEFT JOIN mod_state s ON s.mod_id = m.id
                WHERE s.platform IN ('delisted', 'delisted_suspected')
                   OR s.file = 'missing'
                   OR s.integrity = 'modified'
                   OR s.protection = 'failed'
                ORDER BY m.id
                LIMIT $limit
                """;
            command.Parameters.AddWithValue("$limit", limit);
            return await ReadRowsAsync(command, token).ConfigureAwait(false);
        }, cancellationToken);

    public Task<IReadOnlyList<ProtectionRow>> ListProtectionAsync(int limit, CancellationToken cancellationToken = default)
        => database.WriteAsync<IReadOnlyList<ProtectionRow>>(async (connection, transaction, token) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                SELECT p.id, p.mod_id, COALESCE(NULLIF(m.display_name, ''), m.name, '(档案已删除)'), p.kind, p.root, p.rel_path,
                       p.file_count, p.size_bytes, p.verify_state, p.verified_at, p.created_at
                FROM protection_backup p LEFT JOIN mod m ON m.id = p.mod_id
                WHERE p.kind = 'hard_link'
                ORDER BY p.id DESC
                LIMIT $limit
                """;
            command.Parameters.AddWithValue("$limit", limit);
            var list = new List<ProtectionRow>();
            await using var reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false);
            while (await reader.ReadAsync(token).ConfigureAwait(false))
            {
                list.Add(new ProtectionRow(
                    reader.GetInt64(0),
                    reader.GetInt64(1),
                    reader.GetString(2),
                    reader.GetString(3),
                    reader.IsDBNull(4) ? null : reader.GetString(4),
                    reader.IsDBNull(5) ? null : reader.GetString(5),
                    reader.IsDBNull(6) ? null : reader.GetInt32(6),
                    reader.IsDBNull(7) ? null : reader.GetInt64(7),
                    reader.GetString(8),
                    reader.IsDBNull(9) ? null : SqliteText.ParseUtc(reader.GetString(9)),
                    SqliteText.ParseUtc(reader.GetString(10))));
            }

            return list;
        }, cancellationToken);

    public Task<IReadOnlyList<BackupRow>> ListBackupsAsync(int limit, CancellationToken cancellationToken = default)
        => database.WriteAsync<IReadOnlyList<BackupRow>>(async (connection, transaction, token) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                SELECT p.id, p.mod_id, COALESCE(NULLIF(m.display_name, ''), m.name, '(档案已删除)'), m.app_id, m.workshop_id,
                       p.root, p.size_bytes, p.file_count, p.verify_state, p.verified_at, p.created_at,
                       p.sha256_manifest
                FROM protection_backup p LEFT JOIN mod m ON m.id = p.mod_id
                WHERE p.kind = 'independent'
                ORDER BY p.id DESC
                LIMIT $limit
                """;
            command.Parameters.AddWithValue("$limit", limit);
            return await ReadBackupsAsync(command, token).ConfigureAwait(false);
        }, cancellationToken);

    public Task<IReadOnlyList<RecentOperation>> ListRecentOperationsAsync(int limit, CancellationToken cancellationToken = default)
        => database.WriteAsync<IReadOnlyList<RecentOperation>>(async (connection, transaction, token) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                SELECT at, category, action, target, result, risk_level
                FROM operation_log
                ORDER BY at DESC
                LIMIT $limit
                """;
            command.Parameters.AddWithValue("$limit", limit);
            var list = new List<RecentOperation>();
            await using var reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false);
            while (await reader.ReadAsync(token).ConfigureAwait(false))
            {
                list.Add(new RecentOperation(
                    SqliteText.ParseUtc(reader.GetString(0)),
                    reader.GetString(1),
                    reader.GetString(2),
                    reader.IsDBNull(3) ? null : reader.GetString(3),
                    reader.GetString(4),
                    reader.GetString(5)));
            }

            return list;
        }, cancellationToken);

    private static async Task<IReadOnlyList<BackupRow>> ReadBackupsAsync(Microsoft.Data.Sqlite.SqliteCommand command, CancellationToken token)
    {
        var list = new List<BackupRow>();
        await using var reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false);
        while (await reader.ReadAsync(token).ConfigureAwait(false))
        {
            list.Add(new BackupRow(
                reader.GetInt64(0),
                reader.GetInt64(1),
                reader.GetString(2),
                reader.IsDBNull(3) ? null : reader.GetInt64(3),
                reader.IsDBNull(4) ? null : reader.GetString(4),
                reader.GetString(5),
                reader.IsDBNull(6) ? null : reader.GetInt64(6),
                reader.IsDBNull(7) ? null : reader.GetInt32(7),
                reader.GetString(8),
                reader.IsDBNull(9) ? null : SqliteText.ParseUtc(reader.GetString(9)),
                SqliteText.ParseUtc(reader.GetString(10)),
                reader.IsDBNull(11) ? null : reader.GetString(11)));
        }

        return list;
    }

    public Task<IReadOnlyList<BackupFileRow>> ListBackupFilesAsync(string root, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<BackupFileRow>>(ReadManifest(root));

    /// <summary>manifest.json 是 {"相对路径": "sha256"} 的扁平表；坏文件当"读不到"，不编造内容。</summary>
    private static List<BackupFileRow> ReadManifest(string root)
    {
        var list = new List<BackupFileRow>();
        if (string.IsNullOrWhiteSpace(root))
        {
            return list;
        }

        var path = Path.Combine(root, "manifest.json");
        if (!File.Exists(path))
        {
            return list;
        }

        try
        {
            var map = JsonSerializer.Deserialize<SortedDictionary<string, string>>(File.ReadAllText(path));
            if (map is null)
            {
                return list;
            }

            foreach (var (relative, sha) in map)
            {
                list.Add(new BackupFileRow(relative, sha));
            }
        }
        catch (IOException)
        {
        }
        catch (JsonException)
        {
        }

        return list;
    }

    public Task<IReadOnlyList<RestorePlanRow>> ListRestorePlansAsync(int limit, CancellationToken cancellationToken = default)
        => database.WriteAsync<IReadOnlyList<RestorePlanRow>>(async (connection, transaction, token) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                SELECT id, created_at, mode, total_files, total_bytes, status
                FROM restore_plan ORDER BY id DESC LIMIT $limit;
                """;
            command.Parameters.AddWithValue("$limit", limit);

            var list = new List<RestorePlanRow>();
            await using var reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false);
            while (await reader.ReadAsync(token).ConfigureAwait(false))
            {
                list.Add(new RestorePlanRow(
                    reader.GetInt64(0),
                    SqliteText.ParseUtc(reader.GetString(1)),
                    reader.GetString(2),
                    reader.GetInt32(3),
                    reader.GetInt64(4),
                    reader.GetString(5)));
            }

            return list;
        }, cancellationToken);

    public Task<IReadOnlyList<ScanIssueRow>> ListScanIssuesAsync(long sessionId, int limit, CancellationToken cancellationToken = default)
        => database.WriteAsync<IReadOnlyList<ScanIssueRow>>(async (connection, transaction, token) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                SELECT id, severity, dimension, title, detail FROM scan_issue
                WHERE session_id = CASE WHEN $session > 0 THEN $session ELSE (SELECT COALESCE(MAX(id), 0) FROM scan_session) END
                ORDER BY id DESC LIMIT $limit;
                """;
            command.Parameters.AddWithValue("$session", sessionId);
            command.Parameters.AddWithValue("$limit", limit);

            var list = new List<ScanIssueRow>();
            await using var reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false);
            while (await reader.ReadAsync(token).ConfigureAwait(false))
            {
                list.Add(new ScanIssueRow(
                    reader.GetInt64(0),
                    reader.GetString(1),
                    reader.GetString(2),
                    reader.GetString(3),
                    reader.IsDBNull(4) ? null : reader.GetString(4)));
            }

            return list;
        }, cancellationToken);

    public Task<IReadOnlyList<ScanSessionRow>> ListScanSessionsAsync(int limit, CancellationToken cancellationToken = default)
        => database.WriteAsync<IReadOnlyList<ScanSessionRow>>(async (connection, transaction, token) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                SELECT id, started_at, finished_at, kind, status, files_scanned, issues_found, error
                FROM scan_session ORDER BY id DESC LIMIT $limit;
                """;
            command.Parameters.AddWithValue("$limit", limit);

            var list = new List<ScanSessionRow>();
            await using var reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false);
            while (await reader.ReadAsync(token).ConfigureAwait(false))
            {
                list.Add(new ScanSessionRow(
                    reader.GetInt64(0),
                    SqliteText.ParseUtc(reader.GetString(1)),
                    reader.IsDBNull(2) ? null : SqliteText.ParseUtc(reader.GetString(2)),
                    reader.GetString(3),
                    reader.GetString(4),
                    reader.GetInt32(5),
                    reader.GetInt32(6),
                    reader.IsDBNull(7) ? null : reader.GetString(7)));
            }

            return list;
        }, cancellationToken);

    public Task<ModDetail> GetModDetailAsync(long modId, string? workshopId, CancellationToken cancellationToken = default)
        => database.WriteAsync(async (connection, transaction, token) =>
        {
            var copies = new List<ModCopyRow>();
            var protections = new List<ModProtectionRow>();
            var operations = new List<RecentOperation>();

            await using (var copyCommand = connection.CreateCommand())
            {
                copyCommand.Transaction = transaction;
                copyCommand.CommandText = """
                    SELECT r.path, c.rel_path, c.size_bytes, c.last_seen_at
                    FROM mod_copy c
                    LEFT JOIN library_root r ON r.id = c.library_root_id
                    WHERE c.mod_id = $mod
                    ORDER BY c.is_primary DESC, r.path
                    """;
                copyCommand.Parameters.AddWithValue("$mod", modId);
                await using var reader = await copyCommand.ExecuteReaderAsync(token).ConfigureAwait(false);
                while (await reader.ReadAsync(token).ConfigureAwait(false))
                {
                    copies.Add(new ModCopyRow(
                        reader.IsDBNull(0) ? "（未知库）" : reader.GetString(0),
                        reader.GetString(1),
                        reader.GetInt64(2),
                        SqliteText.ParseUtc(reader.GetString(3))));
                }
            }

            await using (var protectCommand = connection.CreateCommand())
            {
                protectCommand.Transaction = transaction;
                protectCommand.CommandText = """
                    SELECT kind, root, rel_path, file_count, size_bytes, verify_state, created_at
                    FROM protection_backup
                    WHERE mod_id = $mod
                    ORDER BY created_at DESC
                    """;
                protectCommand.Parameters.AddWithValue("$mod", modId);
                await using var reader = await protectCommand.ExecuteReaderAsync(token).ConfigureAwait(false);
                while (await reader.ReadAsync(token).ConfigureAwait(false))
                {
                    protections.Add(new ModProtectionRow(
                        reader.GetString(0),
                        reader.GetString(1),
                        reader.GetString(2),
                        reader.IsDBNull(3) ? null : reader.GetInt32(3),
                        reader.IsDBNull(4) ? null : reader.GetInt64(4),
                        reader.GetString(5),
                        SqliteText.ParseUtc(reader.GetString(6))));
                }
            }

            if (!string.IsNullOrWhiteSpace(workshopId))
            {
                await using var logCommand = connection.CreateCommand();
                logCommand.Transaction = transaction;
                logCommand.CommandText = """
                    SELECT at, category, action, target, result, risk_level
                    FROM operation_log
                    WHERE (target LIKE $target OR target = $mod)
                    ORDER BY at DESC
                    LIMIT 10
                    """;
                logCommand.Parameters.AddWithValue("$target", "%" + workshopId + "%");
                logCommand.Parameters.AddWithValue("$mod", modId.ToString(System.Globalization.CultureInfo.InvariantCulture));
                await using var reader = await logCommand.ExecuteReaderAsync(token).ConfigureAwait(false);
                while (await reader.ReadAsync(token).ConfigureAwait(false))
                {
                    operations.Add(new RecentOperation(
                        SqliteText.ParseUtc(reader.GetString(0)),
                        reader.GetString(1),
                        reader.GetString(2),
                        reader.IsDBNull(3) ? null : reader.GetString(3),
                        reader.GetString(4),
                        reader.GetString(5)));
                }
            }

            return new ModDetail(copies, protections, operations);
        }, cancellationToken);

    public Task<IReadOnlyList<BackupRow>> ListBackupSourcesAsync(long modId, CancellationToken cancellationToken = default)
        => database.WriteAsync(async (connection, transaction, token) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                SELECT p.id, p.mod_id, COALESCE(NULLIF(m.display_name, ''), m.name, '(档案已删除)'), m.app_id, m.workshop_id, p.root, p.size_bytes, p.file_count,
                       p.verify_state, p.verified_at, p.created_at, p.sha256_manifest
                FROM protection_backup p
                LEFT JOIN mod m ON m.id = p.mod_id
                WHERE p.mod_id = $mod AND p.kind = 'independent'
                ORDER BY p.created_at DESC
                """;
            command.Parameters.AddWithValue("$mod", modId);
            return await ReadBackupsAsync(command, token).ConfigureAwait(false);
        }, cancellationToken);

    public Task<IReadOnlyList<RestoreItemRow>> ListRestoreItemsAsync(long planId, CancellationToken cancellationToken = default)
        => database.WriteAsync(async (connection, transaction, token) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                SELECT id, plan_id, mod_id, source_kind, source_path, target_path, priority, status, error
                FROM restore_item
                WHERE plan_id = $plan
                ORDER BY id
                """;
            command.Parameters.AddWithValue("$plan", planId);
            var list = new List<RestoreItemRow>();
            await using var reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false);
            while (await reader.ReadAsync(token).ConfigureAwait(false))
            {
                list.Add(new RestoreItemRow(
                    reader.GetInt64(0),
                    reader.GetInt64(1),
                    reader.GetInt64(2),
                    reader.GetString(3),
                    reader.GetString(4),
                    reader.GetString(5),
                    reader.GetInt32(6),
                    reader.GetString(7),
                    reader.IsDBNull(8) ? null : reader.GetString(8)));
            }

            return (IReadOnlyList<RestoreItemRow>)list;
        }, cancellationToken);

    public Task<ModRow?> FindModAsync(long modId, CancellationToken cancellationToken = default)
        => database.WriteAsync(async (connection, transaction, token) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = $"""
                SELECT {RowColumns}
                FROM mod m LEFT JOIN mod_state s ON s.mod_id = m.id
                WHERE m.id = $mod
                """;
            command.Parameters.AddWithValue("$mod", modId);
            var rows = await ReadRowsAsync(command, token).ConfigureAwait(false);
            return rows.Count == 0 ? null : rows[0];
        }, cancellationToken);

    public Task<IReadOnlyList<MissingIconRow>> ListMissingIconAsync(int limit, CancellationToken cancellationToken = default)
        => database.WriteAsync<IReadOnlyList<MissingIconRow>>(async (connection, transaction, token) =>
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                SELECT m.id, m.app_id, m.workshop_id, c.preview_url
                FROM mod m
                JOIN workshop_catalog c ON c.workshop_id = CAST(m.workshop_id AS INTEGER)
                WHERE m.app_id IS NOT NULL
                  AND m.workshop_id IS NOT NULL AND m.workshop_id <> ''
                  AND (m.icon_path IS NULL OR m.icon_path = '')
                  AND c.outcome = 'found'
                  AND c.preview_url IS NOT NULL AND c.preview_url <> ''
                ORDER BY m.id
                LIMIT $limit;
                """;
            command.Parameters.AddWithValue("$limit", Math.Clamp(limit, 1, 500));

            var list = new List<MissingIconRow>();
            await using var reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false);
            while (await reader.ReadAsync(token).ConfigureAwait(false))
            {
                list.Add(new MissingIconRow(
                    reader.GetInt64(0),
                    reader.GetInt64(1),
                    long.TryParse(reader.GetString(2), out var workshopId) ? workshopId : 0,
                    reader.GetString(3)));
            }

            return list;
        }, cancellationToken);

    private static async Task<IReadOnlyList<ModRow>> ReadRowsAsync(Microsoft.Data.Sqlite.SqliteCommand command, CancellationToken token)
    {
        var list = new List<ModRow>();
        await using var reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false);
        while (await reader.ReadAsync(token).ConfigureAwait(false))
        {
            list.Add(new ModRow(
                reader.GetInt64(0),
                reader.IsDBNull(1) ? null : reader.GetInt64(1),
                reader.IsDBNull(2) ? null : reader.GetString(2),
                reader.GetString(3),
                reader.IsDBNull(4) ? null : reader.GetString(4),
                reader.IsDBNull(5) ? null : reader.GetString(5),
                reader.IsDBNull(6) ? null : reader.GetString(6),
                reader.IsDBNull(7) ? null : reader.GetString(7),
                reader.IsDBNull(8) ? null : reader.GetString(8),
                reader.IsDBNull(9) ? null : (int?)reader.GetInt64(9),
                reader.IsDBNull(10) ? null : reader.GetInt64(10) != 0,
                reader.IsDBNull(11) ? null : reader.GetString(11),
                SqliteText.Subscription(reader.GetString(12)),
                SqliteText.Platform(reader.GetString(13)),
                SqliteText.File(reader.GetString(14)),
                SqliteText.Integrity(reader.GetString(15)),
                SqliteText.Protection(reader.GetString(16)),
                SqliteText.UserManage(reader.GetString(17)),
                reader.GetInt32(18),
                reader.IsDBNull(19) ? null : reader.GetString(19)));
        }

        return list;
    }
}
