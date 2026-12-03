using Swg.Application.Abstractions;

namespace Swg.Infrastructure.Data.Repositories;

public sealed class BaselineRepository(SwgDatabase database) : IBaselineRepository
{
    public Task<long> CreateAsync(string version, IReadOnlyList<(long ModId, BaselineFileEntry File)> files, string? note, CancellationToken cancellationToken)
        => database.WriteAsync(async (connection, transaction, token) =>
        {
            await using var insertBaseline = connection.CreateCommand();
            insertBaseline.Transaction = transaction;
            insertBaseline.CommandText =
                """
                INSERT INTO baseline(version, created_at, note, mod_count)
                VALUES ($version, $createdAt, $note, $modCount)
                RETURNING id;
                """;
            insertBaseline.Parameters.AddWithValue("$version", version);
            insertBaseline.Parameters.AddWithValue("$createdAt", SqliteText.Utc(DateTimeOffset.UtcNow));
            insertBaseline.Parameters.AddWithValue("$note", (object?)note ?? DBNull.Value);
            insertBaseline.Parameters.AddWithValue("$modCount", files.Select(f => f.ModId).Distinct().Count());
            var id = Convert.ToInt64(await insertBaseline.ExecuteScalarAsync(token).ConfigureAwait(false), System.Globalization.CultureInfo.InvariantCulture);

            foreach (var (modId, file) in files)
            {
                await using var insertFile = connection.CreateCommand();
                insertFile.Transaction = transaction;
                insertFile.CommandText =
                    """
                    INSERT INTO baseline_file(baseline_id, mod_id, rel_path, sha256, size_bytes)
                    VALUES ($baselineId, $modId, $relPath, $sha256, $size);
                    """;
                insertFile.Parameters.AddWithValue("$baselineId", id);
                insertFile.Parameters.AddWithValue("$modId", modId);
                insertFile.Parameters.AddWithValue("$relPath", file.RelativePath);
                insertFile.Parameters.AddWithValue("$sha256", file.Sha256);
                insertFile.Parameters.AddWithValue("$size", file.SizeBytes);
                await insertFile.ExecuteNonQueryAsync(token).ConfigureAwait(false);
            }

            return id;
        }, cancellationToken);

    public async Task<IReadOnlyList<(long ModId, BaselineFileEntry File)>> ListLatestAsync(CancellationToken cancellationToken)
    {
        await using var connection = database.Open();
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT f.mod_id, f.rel_path, f.sha256, f.size_bytes
            FROM baseline_file f
            JOIN (SELECT MAX(id) AS id FROM baseline) b ON f.baseline_id = b.id
            ORDER BY f.mod_id, f.rel_path;
            """;

        var result = new List<(long, BaselineFileEntry)>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            result.Add((reader.GetInt64(0), new BaselineFileEntry(reader.GetString(1), reader.GetString(2), reader.GetInt64(3))));
        }

        return result;
    }

    public async Task<int> CountAsync(CancellationToken cancellationToken)
    {
        await using var connection = database.Open();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM baseline;";
        var value = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return Convert.ToInt32(value, System.Globalization.CultureInfo.InvariantCulture);
    }
}
