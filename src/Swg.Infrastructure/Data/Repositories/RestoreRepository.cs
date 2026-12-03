using Swg.Application.Abstractions;

namespace Swg.Infrastructure.Data.Repositories;

/// <summary>恢复计划与明细：计划一次写入，明细逐条更新状态，历史保留不删。</summary>
public sealed class RestoreRepository(SwgDatabase database) : IRestoreRepository
{
    public Task<long> CreatePlanAsync(
        RestorePlanRecord plan,
        IReadOnlyList<RestoreItemRecord> items,
        CancellationToken cancellationToken = default)
        => database.WriteAsync(async (connection, transaction, token) =>
        {
            await using var insertPlan = connection.CreateCommand();
            insertPlan.Transaction = transaction;
            insertPlan.CommandText = """
                INSERT INTO restore_plan(created_at, mode, total_files, total_bytes, status, plan_json)
                VALUES($createdAt, $mode, $files, $bytes, $status, $json)
                RETURNING id;
                """;
            insertPlan.Parameters.AddWithValue("$createdAt", SqliteText.Utc(plan.CreatedAt));
            insertPlan.Parameters.AddWithValue("$mode", plan.Mode);
            insertPlan.Parameters.AddWithValue("$files", plan.TotalFiles);
            insertPlan.Parameters.AddWithValue("$bytes", plan.TotalBytes);
            insertPlan.Parameters.AddWithValue("$status", plan.Status);
            insertPlan.Parameters.AddWithValue("$json", plan.PlanJson);

            var id = Convert.ToInt64(await insertPlan.ExecuteScalarAsync(token).ConfigureAwait(false), System.Globalization.CultureInfo.InvariantCulture);

            foreach (var item in items)
            {
                await using var insertItem = connection.CreateCommand();
                insertItem.Transaction = transaction;
                insertItem.CommandText = """
                    INSERT INTO restore_item(plan_id, mod_id, source_kind, source_path, target_path, priority, status, error)
                    VALUES($plan, $modId, $kind, $source, $target, $priority, $status, $error);
                    """;
                insertItem.Parameters.AddWithValue("$plan", id);
                insertItem.Parameters.AddWithValue("$modId", item.ModId);
                insertItem.Parameters.AddWithValue("$kind", item.SourceKind);
                insertItem.Parameters.AddWithValue("$source", item.SourcePath);
                insertItem.Parameters.AddWithValue("$target", item.TargetPath);
                insertItem.Parameters.AddWithValue("$priority", item.Priority);
                insertItem.Parameters.AddWithValue("$status", item.Status);
                insertItem.Parameters.AddWithValue("$error", (object?)item.Error ?? DBNull.Value);
                await insertItem.ExecuteNonQueryAsync(token).ConfigureAwait(false);
            }

            return id;
        }, cancellationToken);

    public Task<RestorePlanRecord?> GetPlanAsync(long planId, CancellationToken cancellationToken = default)
        => database.WriteAsync<RestorePlanRecord?>(async (connection, transaction, token) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = "SELECT id, created_at, mode, total_files, total_bytes, status, plan_json FROM restore_plan WHERE id = $id;";
            command.Parameters.AddWithValue("$id", planId);

            await using var reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false);
            if (!await reader.ReadAsync(token).ConfigureAwait(false))
            {
                return null;
            }

            return new RestorePlanRecord(
                reader.GetInt64(0),
                SqliteText.ParseUtc(reader.GetString(1)),
                reader.GetString(2),
                reader.GetInt32(3),
                reader.GetInt64(4),
                reader.GetString(5),
                reader.GetString(6));
        }, cancellationToken);

    public Task<IReadOnlyList<RestoreItemRecord>> ListItemsAsync(long planId, CancellationToken cancellationToken = default)
        => database.WriteAsync<IReadOnlyList<RestoreItemRecord>>(async (connection, transaction, token) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                SELECT id, plan_id, mod_id, source_kind, source_path, target_path, priority, status, error
                FROM restore_item WHERE plan_id = $plan ORDER BY id;
                """;
            command.Parameters.AddWithValue("$plan", planId);

            var list = new List<RestoreItemRecord>();
            await using var reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false);
            while (await reader.ReadAsync(token).ConfigureAwait(false))
            {
                list.Add(new RestoreItemRecord(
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

            return list;
        }, cancellationToken);

    public Task UpdateItemAsync(long itemId, string status, string? error, CancellationToken cancellationToken = default)
        => database.WriteAsync<bool>(async (connection, transaction, token) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = "UPDATE restore_item SET status = $status, error = $error WHERE id = $id;";
            command.Parameters.AddWithValue("$status", status);
            command.Parameters.AddWithValue("$error", (object?)error ?? DBNull.Value);
            command.Parameters.AddWithValue("$id", itemId);
            await command.ExecuteNonQueryAsync(token).ConfigureAwait(false);
            return true;
        }, cancellationToken);

    public Task UpdatePlanStatusAsync(long planId, string status, CancellationToken cancellationToken = default)
        => database.WriteAsync<bool>(async (connection, transaction, token) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = "UPDATE restore_plan SET status = $status WHERE id = $id;";
            command.Parameters.AddWithValue("$status", status);
            command.Parameters.AddWithValue("$id", planId);
            await command.ExecuteNonQueryAsync(token).ConfigureAwait(false);
            return true;
        }, cancellationToken);
}
