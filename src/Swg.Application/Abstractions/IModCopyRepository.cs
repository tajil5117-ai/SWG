using Swg.Domain.Model;

namespace Swg.Application.Abstractions;

/// <summary>模组拷贝登记。同一模组的多份拷贝各自一行，禁止合并。</summary>
public interface IModCopyRepository
{
    Task UpsertAsync(ModCopy copy, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ModCopy>> ListByModAsync(long modId, CancellationToken cancellationToken = default);
}
