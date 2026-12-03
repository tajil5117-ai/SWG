using System.IO;
using Microsoft.Data.Sqlite;
using Swg.Infrastructure.Data;
using Swg.Infrastructure.Data.Migrations;

namespace Swg.Infrastructure.Tests;

public sealed class DatabaseMigrationTests : IAsyncLifetime
{
    private string _directory = string.Empty;

    public ValueTask InitializeAsync()
    {
        _directory = TestPaths.NewDirectory("db");
        return ValueTask.CompletedTask;
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DatabaseOptions NewOptions() => DatabaseOptions.ForDataRoot(_directory);

    private static readonly string[] ExpectedTables =
    [
        "schema_version", "library_root", "mod", "mod_state", "mod_copy", "file_record",
        "baseline", "baseline_file", "protection_backup", "restore_plan", "restore_item",
        "workshop_probe", "scan_session", "scan_issue", "operation_log", "db_backup", "setting", "game",
    ];

    [Fact]
    public async Task 首次初始化建出全部表并写入版本号()
    {
        await using var database = new SwgDatabase(NewOptions());

        var outcome = await database.InitializeAsync(TestContext.Current.CancellationToken);

        // 版本号不再写死：加一次迁移就多一版，测试跟着目录走，不逼着改断言。
        var expectedVersion = database.Migrations.Count;
        Assert.Equal(0, outcome.FromVersion);
        Assert.Equal(expectedVersion, outcome.ToVersion);
        Assert.Equal(database.Migrations.Select(m => m.Version).Where(v => v > 0), outcome.Applied);
        Assert.Equal(expectedVersion, database.SchemaVersion);

        var tables = await ReadTableNamesAsync(database);
        foreach (var table in ExpectedTables)
        {
            Assert.Contains(table, tables);
        }
    }

    [Fact]
    public async Task 重复初始化不重复执行迁移()
    {
        var options = NewOptions();
        await using (var first = new SwgDatabase(options))
        {
            await first.InitializeAsync(TestContext.Current.CancellationToken);
        }

        await using var second = new SwgDatabase(options);
        var outcome = await second.InitializeAsync(TestContext.Current.CancellationToken);

        Assert.Empty(outcome.Applied);
        Assert.Equal(second.Migrations.Count, outcome.ToVersion);
    }

    [Fact]
    public async Task 外键约束生效()
    {
        await using var database = new SwgDatabase(NewOptions());
        await database.InitializeAsync(TestContext.Current.CancellationToken);

        await using var connection = database.Open();
        await using var command = connection.CreateCommand();
        command.CommandText =
            "INSERT INTO mod_state VALUES (999, 'unknown','unknown','unknown','unknown','unknown','tracked','2026-01-01T00:00:00.000Z');";

        await Assert.ThrowsAsync<SqliteException>(() => command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task 启用了_WAL_且可读回()
    {
        await using var database = new SwgDatabase(NewOptions());
        await database.InitializeAsync(TestContext.Current.CancellationToken);

        await using var connection = database.Open();
        await using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA journal_mode;";
        var mode = (string?)await command.ExecuteScalarAsync(TestContext.Current.CancellationToken);

        Assert.Equal("wal", mode, ignoreCase: true);
    }

    [Fact]
    public async Task 迁移失败会回滚且版本保持原值()
    {
        var options = NewOptions();
        await using var database = new SwgDatabase(options);
        await database.InitializeAsync(TestContext.Current.CancellationToken);

        // 版本号写死会在加迁移后失效（V003 存在时"3"已经跑过，坏脚本根本不会执行）。
        var brokenVersion = database.Migrations.Count + 1;
        var broken = new List<Migration>(database.Migrations)
        {
            new(brokenVersion, "broken", "CREATE TABLE temp_table(id INTEGER PRIMARY KEY); INSERT INTO not_a_table VALUES (1);"),
        };

        await using var upgraded = new SwgDatabase(options, broken);
        var error = await Assert.ThrowsAsync<MigrationFailedException>(
            () => upgraded.InitializeAsync(TestContext.Current.CancellationToken));

        Assert.Equal(brokenVersion, error.Version);

        var runner = new MigrationRunner(upgraded.Open, broken);
        Assert.Equal(database.Migrations.Count, await runner.GetCurrentVersionAsync(TestContext.Current.CancellationToken));

        await using var connection = upgraded.Open();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='temp_table';";
        Assert.Equal(0L, Convert.ToInt64(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken)));
    }

    [Fact]
    public async Task 升级前会留下数据库安全副本()
    {
        var options = NewOptions();
        await using (var first = new SwgDatabase(options))
        {
            await first.InitializeAsync(TestContext.Current.CancellationToken);
        }

        var existing = MigrationCatalog.FromAssembly();
        var nextVersion = existing.Count + 1;
        var withNext = new List<Migration>(existing)
        {
            new(nextVersion, "add_setting_note", "ALTER TABLE setting ADD COLUMN note TEXT;"),
        };

        await using var upgraded = new SwgDatabase(options, withNext);
        await upgraded.InitializeAsync(TestContext.Current.CancellationToken);

        Assert.True(File.Exists($"{options.DatabasePath}.bak-{existing.Count:000}"));
        Assert.Equal(nextVersion, upgraded.SchemaVersion);
    }

    [Fact]
    public async Task 从_V006_升级到最新保留模组数据并加上本地显示名列()
    {
        var options = NewOptions();
        var pending = MigrationCatalog.FromAssembly().Where(m => m.Version <= 6).ToList();

        await using (var old = new SwgDatabase(options, pending))
        {
            var outcome = await old.InitializeAsync(TestContext.Current.CancellationToken);
            Assert.Equal(6, outcome.ToVersion);
        }

        await using (var connection = new SqliteConnection($"Data Source={options.DatabasePath}"))
        {
            await connection.OpenAsync(TestContext.Current.CancellationToken);
            await using var insert = connection.CreateCommand();
            insert.CommandText = """
                INSERT INTO mod (workshop_id, app_id, name, author, source, identity_confidence, first_seen_at, display_name)
                VALUES ('900001', 646570, '工坊物品 900001', '作者甲', 'workshop', 'confirmed', '2026-12-03T00:00:00Z', '作者的原始名字');
                """;
            await insert.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
        }

        await using var database = new SwgDatabase(options);
        var upgraded = await database.InitializeAsync(TestContext.Current.CancellationToken);

        Assert.Equal(6, upgraded.FromVersion);
        Assert.Equal(database.Migrations.Count, upgraded.ToVersion);

        await using var check = database.Open();
        await using var columns = check.CreateCommand();
        columns.CommandText = "PRAGMA table_info(mod);";
        var names = new List<string>();
        await using (var reader = await columns.ExecuteReaderAsync(TestContext.Current.CancellationToken))
        {
            while (await reader.ReadAsync(TestContext.Current.CancellationToken))
            {
                names.Add(reader.GetString(1));
            }
        }

        Assert.Contains("user_display_name", names);

        await using var row = check.CreateCommand();
        row.CommandText = "SELECT display_name, user_display_name FROM mod WHERE workshop_id = '900001';";
        await using var data = await row.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        Assert.True(await data.ReadAsync(TestContext.Current.CancellationToken));
        Assert.Equal("作者的原始名字", data.GetString(0));
        Assert.True(data.IsDBNull(1));
    }

    [Fact]
    public async Task 独立备份表带校验失败三列()
    {
        await using var database = new SwgDatabase(NewOptions());
        await database.InitializeAsync(TestContext.Current.CancellationToken);

        await using var connection = database.Open();
        await using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA table_info(protection_backup);";

        var columns = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            columns.Add(reader.GetString(1));
        }

        Assert.Contains("verify_state", columns);
        Assert.Contains("verify_failed_at", columns);
        Assert.Contains("verify_reason", columns);
    }

    private static async Task<List<string>> ReadTableNamesAsync(SwgDatabase database)
    {
        await using var connection = database.Open();
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT name FROM sqlite_master WHERE type='table' ORDER BY name;";

        var names = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            names.Add(reader.GetString(0));
        }

        return names;
    }
}
