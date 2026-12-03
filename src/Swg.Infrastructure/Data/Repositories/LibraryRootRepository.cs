using Swg.Application.Abstractions;

namespace Swg.Infrastructure.Data.Repositories;

/// <summary>Steam 库根目录（每卷一个）。掉线不删记录，只把 online 置 0（《02》§四）。</summary>
public sealed class LibraryRootRepository(SwgDatabase database) : ILibraryRootRepository
{
    public Task UpsertAsync(string path, bool online, DateTimeOffset seenAt, CancellationToken cancellationToken = default)
        => database.WriteAsync(async (connection, transaction, token) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText =
                """
                INSERT INTO library_root(path, kind, online, last_seen_at)
                VALUES ($path, 'steam', $online, $seenAt)
                ON CONFLICT(path) DO UPDATE SET
                    online = excluded.online,
                    last_seen_at = excluded.last_seen_at;
                """;
            command.Parameters.AddWithValue("$path", path);
            command.Parameters.AddWithValue("$online", online ? 1 : 0);
            command.Parameters.AddWithValue("$seenAt", SqliteText.Utc(seenAt));

            return await command.ExecuteNonQueryAsync(token).ConfigureAwait(false);
        }, cancellationToken);

    public async Task<IReadOnlyList<LibraryRootRecord>> ListAsync(CancellationToken cancellationToken = default)
    {
        var result = new List<LibraryRootRecord>();

        await using var connection = database.Open();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT id, path, online, last_seen_at FROM library_root ORDER BY path;";

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            result.Add(new LibraryRootRecord(
                reader.GetInt64(0),
                reader.GetString(1),
                reader.GetInt64(2) != 0,
                SqliteText.ParseUtc(reader.GetString(3))));
        }

        return result;
    }

    public async Task<long?> FindIdByPathAsync(string path, CancellationToken cancellationToken = default)
    {
        await using var connection = database.Open();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT id FROM library_root WHERE path = $path;";
        command.Parameters.AddWithValue("$path", path);

        var value = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return value is null or DBNull ? null : Convert.ToInt64(value);
    }
}
