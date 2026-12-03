using Microsoft.Data.Sqlite;
using Swg.Domain.Model;
using Swg.Infrastructure.Data;
using Swg.Infrastructure.Data.Repositories;

namespace Swg.Infrastructure.Tests;

public sealed class ModRepositoryTests : IAsyncLifetime
{
    private SwgDatabase _database = null!;
    private ModRepository _repository = null!;

    public async ValueTask InitializeAsync()
    {
        var directory = TestPaths.NewDirectory("mod-repo");
        _database = new SwgDatabase(DatabaseOptions.ForDataRoot(directory));
        await _database.InitializeAsync(TestContext.Current.CancellationToken);
        _repository = new ModRepository(_database);
    }

    public async ValueTask DisposeAsync() => await _database.DisposeAsync();

    private static Mod NewWorkshopMod(string name = "测试模组", string workshopId = "2211001")
        => new(
            Id: 0,
            AppId: 646570,
            WorkshopId: workshopId,
            Name: name,
            Author: "作者甲",
            Source: ModSource.Workshop,
            IdentityConfidence: IdentityConfidence.Confirmed,
            FirstSeenAt: new DateTimeOffset(2026, 12, 2, 10, 0, 0, TimeSpan.Zero),
            UserTag: null,
            UserNote: null,
            UserHidden: false);

    [Fact]
    public async Task 同一身份重复写入只保留一条并更新字段()
    {
        var token = TestContext.Current.CancellationToken;
        var first = await _repository.UpsertAsync(NewWorkshopMod(), token);
        var second = await _repository.UpsertAsync(NewWorkshopMod("改了名字") with { UserTag = "核心" }, token);

        Assert.Equal(first, second);

        var stored = await _repository.FindByWorkshopIdAsync(646570, "2211001", token);
        Assert.NotNull(stored);
        Assert.Equal("改了名字", stored.Name);
        Assert.Equal("核心", stored.UserTag);
        Assert.Equal(IdentityConfidence.Confirmed, stored.IdentityConfidence);
    }

    [Fact]
    public async Task 不同_AppID_下的相同_WorkshopID_是两个档案()
    {
        var token = TestContext.Current.CancellationToken;
        var a = await _repository.UpsertAsync(NewWorkshopMod() with { AppId = 646570 }, token);
        var b = await _repository.UpsertAsync(NewWorkshopMod() with { AppId = 1234 }, token);

        Assert.NotEqual(a, b);
        Assert.Equal(2, (await _repository.ListAsync(10, token)).Count);
    }

    [Fact]
    public async Task 外部模组没有订阅概念默认不适用()
    {
        var token = TestContext.Current.CancellationToken;
        var id = await _repository.UpsertAsync(
            NewWorkshopMod("外部导入") with { AppId = null, WorkshopId = null, Source = ModSource.External },
            token);

        var state = new ModStateSnapshot(
            id,
            SubscriptionState.NotApplicable,
            PlatformState.Unknown,
            FileState.Present,
            IntegrityState.Unverified,
            ProtectionState.Unprotected,
            UserManageState.Tracked,
            DateTimeOffset.UtcNow);

        await _repository.SaveStateAsync(state, token);
        var loaded = await _repository.GetStateAsync(id, token);

        Assert.NotNull(loaded);
        Assert.Equal(SubscriptionState.NotApplicable, loaded.Subscription);
        Assert.Equal(IntegrityState.Unverified, loaded.Integrity);
    }

    [Fact]
    public async Task 六维状态各存各的不会互相覆盖()
    {
        var token = TestContext.Current.CancellationToken;
        var id = await _repository.UpsertAsync(NewWorkshopMod(), token);

        await _repository.SaveStateAsync(
            new ModStateSnapshot(
                id, SubscriptionState.Subscribed, PlatformState.Delisted, FileState.Missing,
                IntegrityState.Unknown, ProtectionState.BackupOnly, UserManageState.Tracked,
                DateTimeOffset.UtcNow),
            token);

        await _repository.SaveStateAsync(
            new ModStateSnapshot(
                id, SubscriptionState.Subscribed, PlatformState.Delisted, FileState.Missing,
                IntegrityState.Unknown, ProtectionState.BackupOnly, UserManageState.ArchivedByUser,
                DateTimeOffset.UtcNow.AddMinutes(5)),
            token);

        var loaded = await _repository.GetStateAsync(id, token);
        Assert.NotNull(loaded);
        Assert.Equal(PlatformState.Delisted, loaded.Platform);
        Assert.Equal(FileState.Missing, loaded.File);
        Assert.Equal(ProtectionState.BackupOnly, loaded.Protection);
        Assert.Equal(UserManageState.ArchivedByUser, loaded.UserManage);
    }

    [Fact]
    public async Task 给不存在的模组写状态会被外键拒绝()
    {
        var token = TestContext.Current.CancellationToken;
        var orphan = new ModStateSnapshot(
            424242, SubscriptionState.Unknown, PlatformState.Unknown, FileState.Unknown,
            IntegrityState.Unknown, ProtectionState.Unknown, UserManageState.Tracked, DateTimeOffset.UtcNow);

        await Assert.ThrowsAsync<SqliteException>(() => _repository.SaveStateAsync(orphan, token));
    }

    [Fact]
    public async Task 列表带上状态且按写入顺序返回()
    {
        var token = TestContext.Current.CancellationToken;
        var a = await _repository.UpsertAsync(NewWorkshopMod("甲", "1"), token);
        var b = await _repository.UpsertAsync(NewWorkshopMod("乙", "2"), token);
        await _repository.SaveStateAsync(
            new ModStateSnapshot(
                a, SubscriptionState.Subscribed, PlatformState.Available, FileState.Present,
                IntegrityState.Verified, ProtectionState.ProtectedLink, UserManageState.Tracked,
                DateTimeOffset.UtcNow),
            token);

        var list = await _repository.ListAsync(10, token);

        Assert.Equal(2, list.Count);
        Assert.Equal(a, list[0].Mod.Id);
        Assert.NotNull(list[0].State);
        Assert.Equal(IntegrityState.Verified, list[0].State!.Integrity);
        Assert.Equal(b, list[1].Mod.Id);
        Assert.Null(list[1].State);
    }

    [Fact]
    public async Task 本地显示名写入后重扫不会冲掉()
    {
        var token = TestContext.Current.CancellationToken;
        var id = await _repository.UpsertAsync(NewWorkshopMod(), token);

        await _repository.SetUserDisplayNameAsync(id, "我的叫法", token);
        await _repository.UpsertAsync(NewWorkshopMod("工坊物品 2211001") with { DisplayName = "作者原名" }, token);

        var stored = await _repository.FindByWorkshopIdAsync(646570, "2211001", token);
        Assert.NotNull(stored);
        Assert.Equal("我的叫法", stored.UserDisplayName);
        Assert.Equal("作者原名", stored.DisplayName);
    }

    [Fact]
    public async Task 清空本地显示名后回到自动取名()
    {
        var token = TestContext.Current.CancellationToken;
        var id = await _repository.UpsertAsync(NewWorkshopMod(), token);
        await _repository.SetUserDisplayNameAsync(id, "临时名字", token);

        await _repository.SetUserDisplayNameAsync(id, "   ", token);

        var stored = await _repository.FindByWorkshopIdAsync(646570, "2211001", token);
        Assert.NotNull(stored);
        Assert.Null(stored.UserDisplayName);
    }
}
