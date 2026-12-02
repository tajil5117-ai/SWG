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
}
