using Swg.Domain.Model;

namespace Swg.Infrastructure.Data.Repositories;

/// <summary>
/// 模组副本位置（同一模组可能同时存在于多个库/保护目录/独立备份）。
/// 同一相对路径重复扫到只更新观测时间与大小，不新增行。
/// </summary>
public sealed class ModCopyRepository(SwgDatabase database) : Application.Abstractions.IModCopyRepository
{
    public Task UpsertAsync(ModCopy copy, CancellationToken cancellationToken = default)
        => database.WriteAsync(async (connection, transaction, token) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText =
                """
                INSERT INTO mod_copy(mod_id, library_root_id, rel_path, size_bytes, is_primary,
                                     copy_file_state, copy_integrity, copy_protection, last_seen_at)
                VALUES ($modId, $rootId, $relPath, $size, $primary,
                        $fileState, $integrity, $protection, $seenAt)
                ON CONFLICT(mod_id, library_root_id, rel_path) DO UPDATE SET
                    size_bytes = excluded.size_bytes,
                    is_primary = excluded.is_primary,
                    copy_file_state = excluded.copy_file_state,
                    last_seen_at = excluded.last_seen_at;
                """;
            command.Parameters.AddWithValue("$modId", copy.ModId);
            command.Parameters.AddWithValue("$rootId", copy.LibraryRootId);
            command.Parameters.AddWithValue("$relPath", copy.RelativePath);
            command.Parameters.AddWithValue("$size", copy.SizeBytes);
            command.Parameters.AddWithValue("$primary", copy.IsPrimary ? 1 : 0);
            command.Parameters.AddWithValue("$fileState", SqliteText.Of(copy.File));
            command.Parameters.AddWithValue("$integrity", SqliteText.Of(copy.Integrity));
            command.Parameters.AddWithValue("$protection", SqliteText.Of(copy.Protection));
            command.Parameters.AddWithValue("$seenAt", SqliteText.Utc(copy.LastSeenAt));

            return await command.ExecuteNonQueryAsync(token).ConfigureAwait(false);
        }, cancellationToken);

    public async Task<IReadOnlyList<ModCopy>> ListByModAsync(long modId, CancellationToken cancellationToken = default)
    {
        var result = new List<ModCopy>();

        await using var connection = database.Open();
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT id, mod_id, library_root_id, rel_path, size_bytes, is_primary,
                   copy_file_state, copy_integrity, copy_protection, last_seen_at
            FROM mod_copy WHERE mod_id = $modId ORDER BY is_primary DESC, rel_path;
            """;
        command.Parameters.AddWithValue("$modId", modId);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            result.Add(new ModCopy(
                reader.GetInt64(0),
                reader.GetInt64(1),
                reader.GetInt64(2),
                reader.GetString(3),
                reader.GetInt64(4),
                reader.GetInt64(5) != 0,
                SqliteText.File(reader.GetString(6)),
                SqliteText.Integrity(reader.GetString(7)),
                SqliteText.Protection(reader.GetString(8)),
                SqliteText.ParseUtc(reader.GetString(9))));
        }

        return result;
    }
}
