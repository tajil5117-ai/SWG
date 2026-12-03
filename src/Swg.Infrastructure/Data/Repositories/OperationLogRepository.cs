using Swg.Application.Abstractions;
using Swg.Application.Rules;

namespace Swg.Infrastructure.Data.Repositories;

public sealed class OperationLogRepository(SwgDatabase database) : IOperationLogRepository
{
    public Task AppendAsync(OperationLogEntry entry, CancellationToken cancellationToken = default)
        => database.WriteAsync(async (connection, transaction, token) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText =
                """
                INSERT INTO operation_log(at, category, action, target, result, risk_level, detail_json, duration_ms)
                VALUES ($at, $category, $action, $target, $result, $risk, $detail, $duration);
                """;
            command.Parameters.AddWithValue("$at", SqliteText.Utc(entry.At));
            command.Parameters.AddWithValue("$category", entry.Category);
            command.Parameters.AddWithValue("$action", entry.Action);
            command.Parameters.AddWithValue("$target", (object?)entry.Target ?? DBNull.Value);
            command.Parameters.AddWithValue("$result", entry.Result);
            command.Parameters.AddWithValue("$risk", RiskName(entry.RiskLevel));
            command.Parameters.AddWithValue("$detail", (object?)entry.DetailJson ?? DBNull.Value);
            command.Parameters.AddWithValue("$duration", (object?)entry.DurationMs ?? DBNull.Value);

            return await command.ExecuteNonQueryAsync(token).ConfigureAwait(false);
        }, cancellationToken);

    public async Task<IReadOnlyList<OperationLogEntry>> RecentAsync(
        int limit,
        CancellationToken cancellationToken = default)
    {
        await using var connection = database.Open();
        await using var command = connection.CreateCommand();
        command.CommandText =
            """
            SELECT at, category, action, target, result, risk_level, detail_json, duration_ms
            FROM operation_log ORDER BY id DESC LIMIT $limit;
            """;
        command.Parameters.AddWithValue("$limit", limit);

        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var entries = new List<OperationLogEntry>();
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            entries.Add(new OperationLogEntry(
                SqliteText.ParseUtc(reader.GetString(0)),
                reader.GetString(1),
                reader.GetString(2),
                reader.IsDBNull(3) ? null : reader.GetString(3),
                reader.GetString(4),
                RiskLevel(reader.IsDBNull(5) ? null : reader.GetString(5)),
                reader.IsDBNull(6) ? null : reader.GetString(6),
                reader.IsDBNull(7) ? null : reader.GetInt32(7)));
        }

        return entries;
    }

    private static string RiskName(OperationLevel level) => level switch
    {
        OperationLevel.ReadOnly => "L0",
        OperationLevel.PreAuthorized => "L1",
        OperationLevel.RequiresConfirmation => "L2",
        _ => "L3",
    };

    private static OperationLevel RiskLevel(string? name) => name switch
    {
        "L0" => OperationLevel.ReadOnly,
        "L1" => OperationLevel.PreAuthorized,
        "L2" => OperationLevel.RequiresConfirmation,
        "L3" => OperationLevel.Forbidden,
        _ => OperationLevel.ReadOnly,
    };
}
