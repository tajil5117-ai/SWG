using Microsoft.Data.Sqlite;
using Swg.Application.Abstractions;
using Swg.Infrastructure.Data;
using Swg.Infrastructure.Data.Queries;

namespace Swg.Infrastructure.Tests;

public sealed class GameCoverBackfillTests : IAsyncLifetime
{
    private string _directory = string.Empty;
    private SwgDatabase _database = null!;

    public async ValueTask InitializeAsync()
    {
        _directory = TestPaths.NewDirectory("game-cover");
        _database = new SwgDatabase(DatabaseOptions.ForDataRoot(_directory));
        await _database.InitializeAsync(TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync() => await _database.DisposeAsync();

    private sealed class StubResolver(string? path) : IGameCoverResolver
    {
        public List<(long AppId, string? Library)> Calls { get; } = [];

        public string? Resolve(long appId, string? libraryPath)
        {
            Calls.Add((appId, libraryPath));
            return path;
        }
    }

    private async Task InsertGameAsync(long appId, string name, string? coverPath)
    {
        await _database.WriteAsync<int>(async (connection, transaction, token) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = """
                INSERT INTO game (app_id, name, library_path, install_dir, size_bytes, last_updated, last_seen_at,
                                  playtime_minutes, last_played, cover_path)
                VALUES ($app, $name, $lib, NULL, NULL, NULL, $seen, NULL, NULL, $cover);
                """;
            command.Parameters.AddWithValue("$app", appId);
            command.Parameters.AddWithValue("$name", name);
            command.Parameters.AddWithValue("$lib", @"E:\Steam");
            command.Parameters.AddWithValue("$seen", "2026-12-03T00:00:00.000Z");
            command.Parameters.AddWithValue("$cover", (object?)coverPath ?? DBNull.Value);
            await command.ExecuteNonQueryAsync(token);
            return 0;
        }, TestContext.Current.CancellationToken);
    }

    private async Task<string?> ReadCoverAsync(long appId)
    {
        return await _database.WriteAsync<string?>(async (connection, transaction, token) =>
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = "SELECT cover_path FROM game WHERE app_id = $app;";
            command.Parameters.AddWithValue("$app", appId);
            var value = await command.ExecuteScalarAsync(token);
            return value is null or DBNull ? null : (string)value;
        }, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task 缺封面的游戏在查询时补上并写回库()
    {
        var cover = Path.Combine(_directory, "cover.jpg");
        await InsertGameAsync(281990, "Stellaris", null);

        var query = new SqliteLibraryQuery(_database, new StubResolver(cover));
        var rows = await query.ListGamesAsync(TestContext.Current.CancellationToken);

        var row = Assert.Single(rows);
        Assert.Equal(cover, row.CoverPath);
        Assert.Equal(cover, await ReadCoverAsync(281990));
    }

    [Fact]
    public async Task 已有且存在的封面不重新解析()
    {
        var existing = Path.Combine(_directory, "existing.jpg");
        await File.WriteAllBytesAsync(existing, new byte[8192], TestContext.Current.CancellationToken);
        await InsertGameAsync(550, "Left 4 Dead 2", existing);

        var resolver = new StubResolver(Path.Combine(_directory, "ignored.jpg"));
        var rows = await new SqliteLibraryQuery(_database, resolver).ListGamesAsync(TestContext.Current.CancellationToken);

        Assert.Equal(existing, Assert.Single(rows).CoverPath);
        Assert.Empty(resolver.Calls);
        Assert.Equal(existing, await ReadCoverAsync(550));
    }

    [Fact]
    public async Task 记录里是几百字节的占位图时重新解析()
    {
        var tiny = Path.Combine(_directory, "tiny.jpg");
        await File.WriteAllBytesAsync(tiny, new byte[658], TestContext.Current.CancellationToken);
        var good = Path.Combine(_directory, "good.jpg");
        await InsertGameAsync(292030, "The Witcher 3", tiny);

        var rows = await new SqliteLibraryQuery(_database, new StubResolver(good))
            .ListGamesAsync(TestContext.Current.CancellationToken);

        Assert.Equal(good, Assert.Single(rows).CoverPath);
        Assert.Equal(good, await ReadCoverAsync(292030));
    }

    [Fact]
    public async Task 解析不到就保持原样不写库()
    {
        await InsertGameAsync(228980, "Common Redistributables", null);

        var rows = await new SqliteLibraryQuery(_database, new StubResolver(null))
            .ListGamesAsync(TestContext.Current.CancellationToken);

        Assert.Null(Assert.Single(rows).CoverPath);
        Assert.Null(await ReadCoverAsync(228980));
    }
}
