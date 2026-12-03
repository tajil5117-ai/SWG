using Microsoft.Data.Sqlite;
using Swg.Application.Abstractions;

namespace Swg.Infrastructure.Data.Repositories;

/// <summary>scan_session 的写入端：开始写一行、结束补结果。</summary>
public sealed class ScanSessionStore(SwgDatabase database) : IScanSessionStore
{
    public Task<long> StartAsync(string kind, DateTimeOffset startedAt, CancellationToken cancellationToken = default)
        => database.WriteAsync(async (connection, transaction, token) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                INSERT INTO scan_session(started_at, kind, status, files_scanned, issues_found)
                VALUES ($started, $kind, 'running', 0, 0) RETURNING id;
                """;
            command.Parameters.AddWithValue("$started", SqliteText.Utc(startedAt));
            command.Parameters.AddWithValue("$kind", kind);
            var id = await command.ExecuteScalarAsync(token).ConfigureAwait(false);
            return Convert.ToInt64(id);
        }, cancellationToken);

    public Task FinishAsync(long sessionId, DateTimeOffset finishedAt, string status, int filesScanned, int issuesFound, string? error, IReadOnlyList<string> issues, CancellationToken cancellationToken = default)
        => database.WriteAsync(async (connection, transaction, token) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                UPDATE scan_session
                   SET finished_at = $finished, status = $status, files_scanned = $files,
                       issues_found = $issues, error = $error
                 WHERE id = $id;
                """;
            command.Parameters.AddWithValue("$finished", SqliteText.Utc(finishedAt));
            command.Parameters.AddWithValue("$status", status);
            command.Parameters.AddWithValue("$files", filesScanned);
            command.Parameters.AddWithValue("$issues", issuesFound);
            command.Parameters.AddWithValue("$error", (object?)error ?? DBNull.Value);
            command.Parameters.AddWithValue("$id", sessionId);
            await command.ExecuteNonQueryAsync(token).ConfigureAwait(false);

            foreach (var issue in issues)
            {
                await using var issueCommand = connection.CreateCommand();
                issueCommand.Transaction = transaction;
                issueCommand.CommandText = """
                    INSERT INTO scan_issue(session_id, severity, code, title, detail, dimension, target, created_at)
                    VALUES ($session, 'warning', 'scan', $title, NULL, 'file', NULL, $at);
                    """;
                issueCommand.Parameters.AddWithValue("$session", sessionId);
                issueCommand.Parameters.AddWithValue("$title", issue.Length > 400 ? issue[..400] : issue);
                issueCommand.Parameters.AddWithValue("$at", SqliteText.Utc(finishedAt));
                await issueCommand.ExecuteNonQueryAsync(token).ConfigureAwait(false);
            }

            return true;
        }, cancellationToken);
}
