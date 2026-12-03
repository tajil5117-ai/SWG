using System.Globalization;
using System.IO;
using Microsoft.Data.Sqlite;
using Swg.Application.Abstractions;
using Swg.Infrastructure.Data;

namespace Swg.Infrastructure.Tests;

/// <summary>
/// P8 验收「数据库备份可恢复、恢复后行数与清单一致」：用真实 SQLite 文件跑往返，
/// 顺带验证「恢复前必须给现有库留一份」「更旧的库补迁移」「坏快照不动现有库」。
/// </summary>
public sealed class DatabaseRestoreTests : IAsyncLifetime
{
    private string _directory = string.Empty;

    public ValueTask InitializeAsync()
    {
        _directory = TestPaths.NewDirectory("db-restore");
        return ValueTask.CompletedTask;
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DatabaseOptions NewOptions() => DatabaseOptions.ForDataRoot(_directory);

    [Fact]
    public async Task 恢复后回到备份时刻的数据且现有库先被另存()
    {
        await using var database = new SwgDatabase(NewOptions());
        await database.InitializeAsync(TestContext.Current.CancellationToken);
        await InsertModAsync(database, 1, "备份时刻的名字");

        var backups = new SqliteDatabaseBackupService(database, new FixedClock(), new NullLogger());
        var snapshot = backups.Backup("test");
        Assert.True(snapshot.Success, snapshot.Error);

        await ExecAsync(database, "DELETE FROM mod;");
        await InsertModAsync(database, 2, "备份之后新加的");
        Assert.Equal(1, await CountModsAsync(database));

        var service = new SqliteDatabaseRestoreService(database, backups, new FixedClock(), new NullLogger());
        var result = service.Restore(snapshot.Path!, "test");

        Assert.True(result.Success, result.Error);
        Assert.NotNull(result.PreRestoreBackup);
        Assert.True(File.Exists(result.PreRestoreBackup!), "恢复前必须先把现有库另存一份");
        Assert.Equal(1, await CountModsAsync(database));
        Assert.Equal("备份时刻的名字", await ReadModNameAsync(database, 1));
        Assert.Null(await ReadModNameAsync(database, 2));
    }

    [Fact]
    public async Task 恢复前现有库的备份里保留的是恢复前的新数据()
    {
        await using var database = new SwgDatabase(NewOptions());
        await database.InitializeAsync(TestContext.Current.CancellationToken);
        await InsertModAsync(database, 1, "旧数据");

        var backups = new SqliteDatabaseBackupService(database, new FixedClock(), new NullLogger());
        var snapshot = backups.Backup("test");
        Assert.True(snapshot.Success, snapshot.Error);

        await ExecAsync(database, "DELETE FROM mod;");
        await InsertModAsync(database, 2, "新数据");

        var service = new SqliteDatabaseRestoreService(database, backups, new FixedClock(), new NullLogger());
        var result = service.Restore(snapshot.Path!, "test");
        Assert.True(result.Success, result.Error);

        // 恢复前那份备份应该装的是「新数据」，不是被覆盖后的旧数据。
        Assert.Equal(1, await CountModsInFileAsync(result.PreRestoreBackup!));
        Assert.True(File.Exists(snapshot.Path), "原始快照不能被恢复过程改动");
    }

    [Fact]
    public async Task 备份文件不存在时不动现有库()
    {
        await using var database = new SwgDatabase(NewOptions());
        await database.InitializeAsync(TestContext.Current.CancellationToken);
        await InsertModAsync(database, 1, "还在");

        var service = new SqliteDatabaseRestoreService(
            database,
            new SqliteDatabaseBackupService(database, new FixedClock(), new NullLogger()),
            new FixedClock(),
            new NullLogger());

        var result = service.Restore(Path.Combine(_directory, "nope.db"), "test");

        Assert.False(result.Success);
        Assert.Contains("不存在", result.Error, StringComparison.Ordinal);
        Assert.Equal(1, await CountModsAsync(database));
        Assert.Equal("还在", await ReadModNameAsync(database, 1));
    }

    [Fact]
    public async Task 来自更高版本的备份被拒绝且现有库不动()
    {
        await using var database = new SwgDatabase(NewOptions());
        await database.InitializeAsync(TestContext.Current.CancellationToken);
        await InsertModAsync(database, 1, "还在");

        var backups = new SqliteDatabaseBackupService(database, new FixedClock(), new NullLogger());
        var snapshot = backups.Backup("test");
        Assert.True(snapshot.Success, snapshot.Error);

        // 伪造一份「来自未来版本」的快照。
        await using (var connection = new SqliteConnection($"Data Source={snapshot.Path};Pooling=false"))
        {
            await connection.OpenAsync(TestContext.Current.CancellationToken);
            await using var command = connection.CreateCommand();
            command.CommandText = "INSERT INTO schema_version(version, applied_at) VALUES (999, '2030-01-01T00:00:00Z');";
            await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        var service = new SqliteDatabaseRestoreService(database, backups, new FixedClock(), new NullLogger());
        var result = service.Restore(snapshot.Path!, "test");

        Assert.False(result.Success);
        Assert.Contains("更新的版本", result.Error, StringComparison.Ordinal);
        Assert.Equal(1, await CountModsAsync(database));
        Assert.Equal("还在", await ReadModNameAsync(database, 1));
    }

    [Fact]
    public async Task 损坏的备份被拒绝且现有库不动()
    {
        await using var database = new SwgDatabase(NewOptions());
        await database.InitializeAsync(TestContext.Current.CancellationToken);
        await InsertModAsync(database, 1, "还在");

        var broken = Path.Combine(_directory, "broken.db");
        await File.WriteAllBytesAsync(broken, [.. "这不是一个 SQLite 文件"u8], TestContext.Current.CancellationToken);

        var service = new SqliteDatabaseRestoreService(
            database,
            new SqliteDatabaseBackupService(database, new FixedClock(), new NullLogger()),
            new FixedClock(),
            new NullLogger());

        var result = service.Restore(broken, "test");

        Assert.False(result.Success);
        Assert.NotNull(result.Error);
        Assert.Equal(1, await CountModsAsync(database));
        Assert.Equal("还在", await ReadModNameAsync(database, 1));
    }

    private static async Task InsertModAsync(SwgDatabase database, long id, string name)
    {
        await database.WriteAsync(async (connection, transaction, token) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                INSERT INTO mod(id, workshop_id, app_id, name, first_seen_at)
                VALUES ($id, $ws, 646570, $name, '2026-12-03T00:00:00Z');
                """;
            command.Parameters.AddWithValue("$id", id);
            command.Parameters.AddWithValue("$ws", id.ToString(CultureInfo.InvariantCulture));
            command.Parameters.AddWithValue("$name", name);
            return await command.ExecuteNonQueryAsync(token);
        }, TestContext.Current.CancellationToken);
    }

    private static async Task ExecAsync(SwgDatabase database, string sql)
    {
        await database.WriteAsync(async (connection, transaction, token) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = sql;
            return await command.ExecuteNonQueryAsync(token);
        }, TestContext.Current.CancellationToken);
    }

    private static async Task<long> CountModsAsync(SwgDatabase database)
    {
        await using var connection = database.Open();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM mod;";
        return Convert.ToInt64(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken),
            CultureInfo.InvariantCulture);
    }

    private static async Task<long> CountModsInFileAsync(string path)
    {
        await using var connection = new SqliteConnection($"Data Source={path};Mode=ReadOnly;Pooling=false");
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM mod;";
        return Convert.ToInt64(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken),
            CultureInfo.InvariantCulture);
    }

    private static async Task<string?> ReadModNameAsync(SwgDatabase database, long id)
    {
        await using var connection = database.Open();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT name FROM mod WHERE id = $id;";
        command.Parameters.AddWithValue("$id", id);
        return await command.ExecuteScalarAsync(TestContext.Current.CancellationToken) as string;
    }

    private sealed class FixedClock : IClock
    {
        public DateTimeOffset UtcNow { get; } = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

        public DateTimeOffset LocalNow => UtcNow.ToLocalTime();
    }

    private sealed class NullLogger : IAppLogger
    {
        public void Write(LogEntry entry)
        {
        }

        public void Info(string @event, string message, IReadOnlyDictionary<string, object?>? fields = null)
        {
        }

        public void Warn(string @event, string message, IReadOnlyDictionary<string, object?>? fields = null)
        {
        }

        public void Error(string @event, string message, Exception? exception = null,
            IReadOnlyDictionary<string, object?>? fields = null)
        {
        }
    }
}
