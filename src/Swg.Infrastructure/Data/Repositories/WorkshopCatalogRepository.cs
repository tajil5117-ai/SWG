using Swg.Application.Workshop;
using Microsoft.Data.Sqlite;
using Swg.Application.Abstractions;

namespace Swg.Infrastructure.Data.Repositories;

public sealed class WorkshopCatalogRepository(SwgDatabase database) : IWorkshopCatalogRepository
{
    public Task UpsertManyAsync(long appId, IReadOnlyList<CatalogEntry> entries, DateTimeOffset checkedAt, CancellationToken cancellationToken = default)
        => database.WriteAsync(async (connection, transaction, token) =>
        {
            foreach (var entry in entries)
            {
                await using var command = connection.CreateCommand();
                command.Transaction = transaction;
                command.CommandText =
                    """
                    INSERT INTO workshop_catalog(workshop_id, app_id, outcome, title, preview_url, banned, visibility, subscriptions, checked_at, detail)
                    VALUES ($id,
                        COALESCE(NULLIF($appId, 0),
                                 (SELECT CAST(m.app_id AS INTEGER) FROM mod m WHERE m.workshop_id = CAST($id AS TEXT))),
                        $outcome, $title, $preview, $banned, $visibility, $subs, $checkedAt, $detail)
                    ON CONFLICT(workshop_id) DO UPDATE SET
                        app_id = excluded.app_id, outcome = excluded.outcome, title = excluded.title,
                        preview_url = excluded.preview_url, banned = excluded.banned,
                        visibility = excluded.visibility, subscriptions = excluded.subscriptions,
                        checked_at = excluded.checked_at, detail = excluded.detail;
                    """;
                command.Parameters.AddWithValue("$id", entry.WorkshopId);
                command.Parameters.AddWithValue("$appId", appId);
                command.Parameters.AddWithValue("$outcome", CatalogText.ToStorage(entry.Outcome));
                command.Parameters.AddWithValue("$title", (object?)entry.Title ?? DBNull.Value);
                command.Parameters.AddWithValue("$preview", (object?)entry.PreviewUrl ?? DBNull.Value);
                command.Parameters.AddWithValue("$banned", entry.Banned is null ? DBNull.Value : entry.Banned.Value ? 1 : 0);
                command.Parameters.AddWithValue("$visibility", (object?)entry.Visibility ?? DBNull.Value);
                command.Parameters.AddWithValue("$subs", (object?)entry.Subscriptions ?? DBNull.Value);
                command.Parameters.AddWithValue("$checkedAt", SqliteText.Utc(checkedAt));
                command.Parameters.AddWithValue("$detail", (object?)entry.Detail ?? DBNull.Value);
                await command.ExecuteNonQueryAsync(token).ConfigureAwait(false);
            }

            return entries.Count;
        }, cancellationToken);

    public async Task<IReadOnlyList<CatalogRecord>> ListAsync(CancellationToken cancellationToken = default)
    {
        var list = new List<CatalogRecord>();
        await using var connection = database.Open();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT workshop_id, app_id, outcome, title, preview_url, banned, visibility, subscriptions, checked_at, detail FROM workshop_catalog;";
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            list.Add(new CatalogRecord(
                reader.GetInt64(0),
                reader.IsDBNull(1) ? null : reader.GetInt64(1),
                CatalogText.Parse(reader.GetString(2)),
                reader.IsDBNull(3) ? null : reader.GetString(3),
                reader.IsDBNull(4) ? null : reader.GetString(4),
                reader.IsDBNull(5) ? null : reader.GetInt64(5) != 0,
                reader.IsDBNull(6) ? null : (int)reader.GetInt64(6),
                reader.IsDBNull(7) ? null : reader.GetInt64(7),
                SqliteText.ParseUtc(reader.GetString(8)),
                reader.IsDBNull(9) ? null : reader.GetString(9)));
        }

        return list;
    }

    public async Task<IReadOnlyList<long>> ListStaleAsync(TimeSpan maxAge, DateTimeOffset now, int limit, CancellationToken cancellationToken = default)
    {
        var list = new List<long>();
        await using var connection = database.Open();
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT m.workshop_id
            FROM mod m
            LEFT JOIN workshop_catalog c ON c.workshop_id = CAST(m.workshop_id AS INTEGER)
            WHERE m.source = 'workshop' AND m.workshop_id IS NOT NULL
              AND (c.checked_at IS NULL OR c.checked_at < $threshold)
            ORDER BY COALESCE(c.checked_at, '') ASC, m.id ASC
            LIMIT $limit;
            """;
        command.Parameters.AddWithValue("$threshold", SqliteText.Utc(now - maxAge));
        command.Parameters.AddWithValue("$limit", limit);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            if (long.TryParse(reader.GetString(0), out var id))
            {
                list.Add(id);
            }
        }

        return list;
    }
}
