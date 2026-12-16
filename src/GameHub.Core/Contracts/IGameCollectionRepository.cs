using GameHub.Core.Domain;

namespace GameHub.Core.Contracts;

public interface IGameCollectionRepository
{
    Task<IReadOnlyList<GameCollection>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Game>> GetGamesAsync(Guid collectionId, CancellationToken cancellationToken = default);
    Task AddAsync(GameCollection collection, CancellationToken cancellationToken = default);
    Task AddGameAsync(Guid collectionId, Guid gameId, CancellationToken cancellationToken = default);
    Task RemoveGameAsync(Guid collectionId, Guid gameId, CancellationToken cancellationToken = default);
    Task RemoveAsync(Guid collectionId, CancellationToken cancellationToken = default);
}
