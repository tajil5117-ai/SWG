using Swg.Domain.Model;

namespace Swg.Application.Abstractions;

public sealed record ModWithState(Mod Mod, ModStateSnapshot? State);

/// <summary>模组档案仓储。档案与文件是否存在无关，文件没了档案也要在（《02》§二）。</summary>
public interface IModRepository
{
    /// <summary>按 AppID+WorkshopID 幂等写入；外部模组（无 WorkshopID）每次新建，去重靠副本路径。</summary>
    Task<long> UpsertAsync(Mod mod, CancellationToken cancellationToken = default);

    Task<Mod?> FindByWorkshopIdAsync(long appId, string workshopId, CancellationToken cancellationToken = default);

    Task<ModStateSnapshot?> GetStateAsync(long modId, CancellationToken cancellationToken = default);

    Task SaveStateAsync(ModStateSnapshot state, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ModWithState>> ListAsync(int limit, CancellationToken cancellationToken = default);

    /// <summary>写本地显示名；传 null 或空白表示清除，回到自动取名（作者原名 → 工坊标题 → 工坊物品 id）。</summary>
    Task SetUserDisplayNameAsync(long modId, string? name, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    /// <summary>缩略图落地后回写绝对路径；清空表示本地没有可用图。默认空实现，测试替身不必跟着改。</summary>
    Task UpdateIconPathAsync(long modId, string? iconPath, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}
