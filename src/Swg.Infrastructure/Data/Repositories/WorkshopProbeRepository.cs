using System.Globalization;
using Swg.Application.Abstractions;

namespace Swg.Infrastructure.Data.Repositories;

/// <summary>平台探测记录仓储：只追加，不更新历史（审计需要原始观测）。</summary>
public sealed class WorkshopProbeRepository : IWorkshopProbeRepository
{
    private readonly SwgDatabase _database;

    public WorkshopProbeRepository(SwgDatabase database)
    {
        _database = database;
    }

    public Task AddAsync(WorkshopProbeRecord record, CancellationToken cancellationToken = default)
        => _database.WriteAsync<bool>(
            async (connection, transaction, ct) =>
            {
                await Task.CompletedTask.ConfigureAwait(false);
                await using var command = connection.CreateCommand();
                command.Transaction = transaction;
                command.CommandText = """
                    INSERT INTO workshop_probe(app_id, workshop_id, checked_at, outcome, http_status, is_valid_evidence, note)
                    VALUES($app, $workshop, $checkedAt, $outcome, $status, $evidence, $note);
                    """;
                command.Parameters.AddWithValue("$app", record.AppId);
                command.Parameters.AddWithValue("$workshop", record.WorkshopId);
                command.Parameters.AddWithValue("$checkedAt", SqliteText.Utc(record.CheckedAt));
                command.Parameters.AddWithValue("$outcome", record.Outcome);
                command.Parameters.AddWithValue("$status", (object?)record.HttpStatus ?? DBNull.Value);
                command.Parameters.AddWithValue("$evidence", record.IsValidEvidence ? 1 : 0);
                command.Parameters.AddWithValue("$note", (object?)record.Note ?? DBNull.Value);
                await command.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
                return true;
            },
            cancellationToken);

    public Task<IReadOnlyList<WorkshopProbeRecord>> ListRecentAsync(
        long appId,
        long workshopId,
        int limit,
        CancellationToken cancellationToken = default)
        => _database.WriteAsync<IReadOnlyList<WorkshopProbeRecord>>(
            async (connection, transaction, ct) =>
            {
                await using var command = connection.CreateCommand();
                command.Transaction = transaction;
                command.CommandText = """
                    SELECT checked_at, outcome, http_status, is_valid_evidence, note
                    FROM workshop_probe
                    WHERE app_id = $app AND workshop_id = $workshop
                    ORDER BY checked_at DESC, id DESC
                    LIMIT $limit;
                    """;
                command.Parameters.AddWithValue("$app", appId);
                command.Parameters.AddWithValue("$workshop", workshopId);
                command.Parameters.AddWithValue("$limit", limit);

                var list = new List<WorkshopProbeRecord>(limit);
                await using var reader = await command.ExecuteReaderAsync(ct).ConfigureAwait(false);
                while (await reader.ReadAsync(ct).ConfigureAwait(false))
                {
                    list.Add(new WorkshopProbeRecord(
                        appId,
                        workshopId,
                        SqliteText.ParseUtc(reader.GetString(0)),
                        reader.GetString(1),
                        reader.IsDBNull(2) ? null : reader.GetInt32(2),
                        reader.GetInt32(3) == 1,
                        reader.IsDBNull(4) ? null : reader.GetString(4)));
                }

                return list;
            },
            cancellationToken);
}
