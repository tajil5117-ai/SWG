using Swg.Domain.Model;

namespace Swg.Application.Abstractions;

public interface IGameRepository
{
    Task UpsertManyAsync(IReadOnlyList<InstalledGame> games, CancellationToken cancellationToken);

    Task<IReadOnlyList<InstalledGame>> ListAsync(CancellationToken cancellationToken);
}
