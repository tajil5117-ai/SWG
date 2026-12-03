using Swg.Infrastructure.Data;
using Swg.Infrastructure.Data.Queries;

namespace Swg.Infrastructure.Tests;

public sealed class ModRowGameNameTests : IAsyncLifetime
{
    private string _directory = string.Empty;
    private SwgDatabase _database = null!;

    public async ValueTask InitializeAsync()
    {
        _directory = TestPaths.NewDirectory("mod-game-name");
        _database = new SwgDatabase(DatabaseOptions.ForDataRoot(_directory));
        await _database.InitializeAsync(TestContext.Current.CancellationToken);

        await _database.WriteAsync<int>(async (connection, transaction, token) =>
        {
            await using var game = connection.CreateCommand();
            game.Transaction = transaction;
            game.CommandText = """
                INSERT INTO game (app_id, name, library_path, last_seen_at)
                VALUES (646570, 'Slay the Spire', 'E:\Steam', '2026-12-03T00:00:00.000Z');
                INSERT INTO mod (app_id, workshop_id, name, source, identity_confidence, first_seen_at)
                VALUES (646570, '1604217246', 'BaseMod', 'steam', 'high', '2026-12-03T00:00:00.000Z');
                INSERT INTO mod (app_id, workshop_id, name, source, identity_confidence, first_seen_at)
                VALUES (999999, '123', '外部导入的东西', 'external', 'low', '2026-12-03T00:00:00.000Z');
                """;
            await game.ExecuteNonQueryAsync(token);
            return 0;
        }, TestContext.Current.CancellationToken);
    }

    public async ValueTask DisposeAsync() => await _database.DisposeAsync();

    [Fact]
    public async Task 模组行带上所属游戏名_没有游戏名的留空由界面兜底()
    {
        var rows = await new SqliteLibraryQuery(_database).ListModsAsync(50, 0, TestContext.Current.CancellationToken);

        var steam = Assert.Single(rows, r => r.Name == "BaseMod");
        Assert.Equal(646570, steam.AppId);
        Assert.Equal("Slay the Spire", steam.GameName);

        var external = Assert.Single(rows, r => r.Name == "外部导入的东西");
        Assert.Null(external.GameName);
    }
}
