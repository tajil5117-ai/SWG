using Swg.Application.Abstractions;

namespace Swg.Infrastructure.Data.Repositories;

public sealed class ModCleanupRepository(SwgDatabase database) : IModCleanupRepository
{
    public Task<long> AddAsync(ModCleanupRecord record, CancellationToken cancellationToken)
        => database.WriteAsync(async (connection, transaction, token) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText =
                """
                INSERT INTO mod_cleanup(mod_id, app_id, workshop_id, original_path, isolated_path, state, created_at, updated_at)
                VALUES ($modId, $appId, $workshopId, $original, $isolated, $state, $createdAt, $updatedAt)
                RETURNING id;
                """;
            command.Parameters.AddWithValue("$modId", record.ModId);
            command.Parameters.AddWithValue("$appId", record.AppId);
            command.Parameters.AddWithValue("$workshopId", record.WorkshopId);
            command.Parameters.AddWithValue("$original", record.OriginalPath);
            command.Parameters.AddWithValue("$isolated", record.IsolatedPath);
            command.Parameters.AddWithValue("$state", StateText(record.State));
            command.Parameters.AddWithValue("$createdAt", SqliteText.Utc(record.CreatedAt));
            command.Parameters.AddWithValue("$updatedAt",
                (object?)(record.UpdatedAt is { } ua ? SqliteText.Utc(ua) : null) ?? DBNull.Value);

            var id = await command.ExecuteScalarAsync(token).ConfigureAwait(false);
            return Convert.ToInt64(id, System.Globalization.CultureInfo.InvariantCulture);
        }, cancellationToken);

    public async Task<IReadOnlyList<ModCleanupRecord>> ListByModAsync(long modId, CancellationToken cancellationToken)
    {
        await using var connection = database.Open();
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT id, mod_id, app_id, workshop_id, original_path, isolated_path, state, created_at, updated_at
            FROM mod_cleanup
            WHERE mod_id = $modId
            ORDER BY id DESC;
            """;
        command.Parameters.AddWithValue("$modId", modId);

        var result = new List<ModCleanupRecord>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            result.Add(Read(reader));
        }

        return result;
    }

    public async Task<ModCleanupRecord?> FindIsolatedAsync(long modId, CancellationToken cancellationToken)
    {
        await using var connection = database.Open();
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT id, mod_id, app_id, workshop_id, original_path, isolated_path, state, created_at, updated_at
            FROM mod_cleanup
            WHERE mod_id = $modId AND state = 'isolated'
            ORDER BY id DESC
            LIMIT 1;
            """;
        command.Parameters.AddWithValue("$modId", modId);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        return await reader.ReadAsync(cancellationToken).ConfigureAwait(false) ? Read(reader) : null;
    }

    public Task UpdateStateAsync(long id, ModCleanupState state, DateTimeOffset updatedAt, CancellationToken cancellationToken)
        => database.WriteAsync(async (connection, transaction, token) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = "UPDATE mod_cleanup SET state = $state, updated_at = $updatedAt WHERE id = $id;";
            command.Parameters.AddWithValue("$state", StateText(state));
            command.Parameters.AddWithValue("$updatedAt", SqliteText.Utc(updatedAt));
            command.Parameters.AddWithValue("$id", id);
            await command.ExecuteNonQueryAsync(token).ConfigureAwait(false);
            return true;
        }, cancellationToken);

    private static ModCleanupRecord Read(Microsoft.Data.Sqlite.SqliteDataReader reader) => new(
        reader.GetInt64(0),
        reader.GetInt64(1),
        reader.GetInt64(2),
        reader.GetString(3),
        reader.GetString(4),
        reader.GetString(5),
        ParseState(reader.GetString(6)),
        SqliteText.ParseUtc(reader.GetString(7)),
        reader.IsDBNull(8) ? null : SqliteText.ParseUtc(reader.GetString(8)));

    private static string StateText(ModCleanupState state) => state switch
    {
        ModCleanupState.Isolated => "isolated",
        ModCleanupState.Deleted => "deleted",
        _ => "resumed",
    };

    private static ModCleanupState ParseState(string text) => text switch
    {
        "isolated" => ModCleanupState.Isolated,
        "deleted" => ModCleanupState.Deleted,
        _ => ModCleanupState.Resumed,
    };
}
