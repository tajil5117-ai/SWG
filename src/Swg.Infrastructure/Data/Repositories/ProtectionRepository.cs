using Swg.Application.Abstractions;

namespace Swg.Infrastructure.Data.Repositories;

public sealed class ProtectionRepository(SwgDatabase database) : IProtectionRepository
{
    public Task<long> AddAsync(ProtectionRecord record, CancellationToken cancellationToken)
        => database.WriteAsync(async (connection, transaction, token) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText =
                """
                INSERT INTO protection_backup(mod_id, kind, root, rel_path, size_bytes, file_count,
                                              sha256_manifest, verified_at, verify_state,
                                              verify_failed_at, verify_reason, created_at)
                VALUES ($modId, $kind, $root, $relPath, $size, $files,
                        $manifest, $verifiedAt, $verifyState, $failedAt, $reason, $createdAt)
                RETURNING id;
                """;
            command.Parameters.AddWithValue("$modId", record.ModId);
            command.Parameters.AddWithValue("$kind", record.Kind);
            command.Parameters.AddWithValue("$root", record.Root);
            command.Parameters.AddWithValue("$relPath", record.RelativePath);
            command.Parameters.AddWithValue("$size", (object?)record.SizeBytes ?? DBNull.Value);
            command.Parameters.AddWithValue("$files", (object?)record.FileCount ?? DBNull.Value);
            command.Parameters.AddWithValue("$manifest", (object?)record.Sha256Manifest ?? DBNull.Value);
            command.Parameters.AddWithValue("$verifiedAt", (object?)(record.VerifiedAt is { } va ? SqliteText.Utc(va) : null) ?? DBNull.Value);
            command.Parameters.AddWithValue("$verifyState", record.VerifyState);
            command.Parameters.AddWithValue("$failedAt", (object?)(record.VerifyFailedAt is { } fa ? SqliteText.Utc(fa) : null) ?? DBNull.Value);
            command.Parameters.AddWithValue("$reason", (object?)record.VerifyReason ?? DBNull.Value);
            command.Parameters.AddWithValue("$createdAt", SqliteText.Utc(record.CreatedAt));

            var id = await command.ExecuteScalarAsync(token).ConfigureAwait(false);
            return Convert.ToInt64(id, System.Globalization.CultureInfo.InvariantCulture);
        }, cancellationToken);

    public async Task<IReadOnlyList<ProtectionRecord>> ListByModAsync(long modId, CancellationToken cancellationToken)
    {
        await using var connection = database.Open();
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT id, mod_id, kind, root, rel_path, size_bytes, file_count, sha256_manifest,
                   verified_at, verify_state, verify_failed_at, verify_reason, created_at
            FROM protection_backup
            WHERE mod_id = $modId
            ORDER BY id;
            """;
        command.Parameters.AddWithValue("$modId", modId);

        var result = new List<ProtectionRecord>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            result.Add(new ProtectionRecord(
                reader.GetInt64(0),
                reader.GetInt64(1),
                reader.GetString(2),
                reader.GetString(3),
                reader.GetString(4),
                reader.IsDBNull(5) ? null : reader.GetInt64(5),
                reader.IsDBNull(6) ? null : reader.GetInt32(6),
                reader.IsDBNull(7) ? null : reader.GetString(7),
                reader.IsDBNull(8) ? null : SqliteText.ParseUtc(reader.GetString(8)),
                reader.GetString(9),
                reader.IsDBNull(10) ? null : SqliteText.ParseUtc(reader.GetString(10)),
                reader.IsDBNull(11) ? null : reader.GetString(11),
                SqliteText.ParseUtc(reader.GetString(12))));
        }

        return result;
    }

    public Task UpdateVerifyAsync(long id, string verifyState, DateTimeOffset? failedAt, string? reason, CancellationToken cancellationToken)
        => database.WriteAsync(async (connection, transaction, token) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText =
                """
                UPDATE protection_backup
                SET verify_state = $state,
                    verify_failed_at = $failedAt,
                    verify_reason = $reason,
                    verified_at = CASE WHEN $state = 'verified' THEN $now ELSE verified_at END
                WHERE id = $id;
                """;
            command.Parameters.AddWithValue("$state", verifyState);
            command.Parameters.AddWithValue("$failedAt", (object?)(failedAt is { } f ? SqliteText.Utc(f) : null) ?? DBNull.Value);
            command.Parameters.AddWithValue("$reason", (object?)reason ?? DBNull.Value);
            command.Parameters.AddWithValue("$now", SqliteText.Utc(DateTimeOffset.UtcNow));
            command.Parameters.AddWithValue("$id", id);
            return await command.ExecuteNonQueryAsync(token).ConfigureAwait(false);
        }, cancellationToken);

    public async Task<bool> ExistsAsync(long modId, string kind, string relativePath, CancellationToken cancellationToken)
    {
        await using var connection = database.Open();
        await using var command = connection.CreateCommand();
        command.CommandText =
            "SELECT 1 FROM protection_backup WHERE mod_id = $modId AND kind = $kind AND rel_path = $relPath LIMIT 1;";
        command.Parameters.AddWithValue("$modId", modId);
        command.Parameters.AddWithValue("$kind", kind);
        command.Parameters.AddWithValue("$relPath", relativePath);

        var value = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return value is not null;
    }

    public Task<IReadOnlyList<ProtectionRecord>> ListByKindAsync(string kind, int limit, CancellationToken cancellationToken)
        => database.WriteAsync<IReadOnlyList<ProtectionRecord>>(async (connection, transaction, token) =>
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                SELECT id, mod_id, kind, root, rel_path, size_bytes, file_count, sha256_manifest,
                       verified_at, verify_state, verify_failed_at, verify_reason, created_at
                FROM protection_backup
                WHERE kind = $kind
                ORDER BY id DESC
                LIMIT $limit
                """;
            command.Parameters.AddWithValue("$kind", kind);
            command.Parameters.AddWithValue("$limit", limit);
            var list = new List<ProtectionRecord>();
            using var reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false);
            while (await reader.ReadAsync(token).ConfigureAwait(false))
            {
                list.Add(new ProtectionRecord(
                    reader.GetInt64(0),
                    reader.GetInt64(1),
                    reader.GetString(2),
                    reader.GetString(3),
                    reader.GetString(4),
                    reader.IsDBNull(5) ? null : reader.GetInt64(5),
                    reader.IsDBNull(6) ? null : reader.GetInt32(6),
                    reader.IsDBNull(7) ? null : reader.GetString(7),
                    reader.IsDBNull(8) ? null : SqliteText.ParseUtc(reader.GetString(8)),
                    reader.GetString(9),
                    reader.IsDBNull(10) ? null : SqliteText.ParseUtc(reader.GetString(10)),
                    reader.IsDBNull(11) ? null : reader.GetString(11),
                    SqliteText.ParseUtc(reader.GetString(12))));
            }

            return list;
        }, cancellationToken);
}
