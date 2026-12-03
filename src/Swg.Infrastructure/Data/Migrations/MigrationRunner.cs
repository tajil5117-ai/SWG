using System.Globalization;
using Microsoft.Data.Sqlite;

namespace Swg.Infrastructure.Data.Migrations;

public sealed class MigrationFailedException(int version, string name, Exception inner)
    : Exception($"迁移 V{version:000}__{name} 执行失败，已回滚，库版本保持不变。", inner)
{
    public int Version { get; } = version;
}

public sealed record MigrationOutcome(int FromVersion, int ToVersion, IReadOnlyList<int> Applied);

/// <summary>
/// 迁移执行器：读 schema_version，按序执行未应用脚本，单脚本单事务，
/// 失败立即回滚并保持原版本（禁止 EnsureCreated 式重建，用户数据不可丢）。
/// </summary>
public sealed class MigrationRunner(Func<SqliteConnection> openConnection, IReadOnlyList<Migration> migrations)
{
    private const string BootstrapSql =
        "CREATE TABLE IF NOT EXISTS schema_version(version INTEGER PRIMARY KEY, applied_at TEXT NOT NULL);";

    public IReadOnlyList<Migration> Migrations { get; } = migrations;

    public async Task<int> GetCurrentVersionAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = openConnection();
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await EnsureBootstrapAsync(connection, cancellationToken).ConfigureAwait(false);
        return await GetVersionAsync(connection, null, cancellationToken).ConfigureAwait(false);
    }

    public async Task<MigrationOutcome> RunAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = openConnection();
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await EnsureBootstrapAsync(connection, cancellationToken).ConfigureAwait(false);

        var from = await GetVersionAsync(connection, null, cancellationToken).ConfigureAwait(false);
        var applied = new List<int>();
        var current = from;

        foreach (var migration in Migrations.Where(item => item.Version > from).OrderBy(item => item.Version))
        {
            cancellationToken.ThrowIfCancellationRequested();

            await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                await using var command = connection.CreateCommand();
                command.Transaction = (SqliteTransaction)transaction;
                command.CommandText = migration.Sql;
                await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);

                await using var stamp = connection.CreateCommand();
                stamp.Transaction = (SqliteTransaction)transaction;
                stamp.CommandText = "INSERT INTO schema_version(version, applied_at) VALUES ($version, $at);";
                stamp.Parameters.AddWithValue("$version", migration.Version);
                stamp.Parameters.AddWithValue("$at", SqliteText.Utc(DateTimeOffset.UtcNow));
                await stamp.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);

                await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
                applied.Add(migration.Version);
                current = migration.Version;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                await transaction.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                throw new MigrationFailedException(migration.Version, migration.Name, ex);
            }
        }

        return new MigrationOutcome(from, current, applied);
    }

    private static async Task EnsureBootstrapAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = BootstrapSql;
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task<int> GetVersionAsync(
        SqliteConnection connection,
        SqliteTransaction? transaction,
        CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "SELECT COALESCE(MAX(version), 0) FROM schema_version;";
        var value = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
        return Convert.ToInt32(value, CultureInfo.InvariantCulture);
    }
}
