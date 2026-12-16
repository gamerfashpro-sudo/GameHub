using GameHub.Core.Contracts;
using GameHub.Core.Domain;

namespace GameHub.Core.Services;

public sealed class GameCollectionService(IGameCollectionRepository repository, IGameRepository games)
{
    public Task<IReadOnlyList<GameCollection>> GetCollectionsAsync(CancellationToken cancellationToken = default) =>
        repository.GetAllAsync(cancellationToken);

    public Task<IReadOnlyList<Game>> GetGamesAsync(Guid collectionId, CancellationToken cancellationToken = default) =>
        repository.GetGamesAsync(collectionId, cancellationToken);

    public async Task<GameCollection> CreateAsync(string name, string? description = null, CancellationToken cancellationToken = default)
    {
        var normalizedName = name?.Trim();
        if (string.IsNullOrWhiteSpace(normalizedName))
            throw new ArgumentException("Collection name cannot be empty.", nameof(name));

        var existing = await repository.GetAllAsync(cancellationToken);
        if (existing.Any(x => x.Name.Equals(normalizedName, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("A collection with this name already exists.");

        var collection = new GameCollection(normalizedName);
        collection.SetDescription(description);
        await repository.AddAsync(collection, cancellationToken);
        return collection;
    }

    public async Task AddGameAsync(Guid collectionId, Guid gameId, CancellationToken cancellationToken = default)
    {
        if (await games.GetByIdAsync(gameId, cancellationToken) is null)
            throw new InvalidOperationException("The selected game is no longer in the library.");
        await repository.AddGameAsync(collectionId, gameId, cancellationToken);
    }

    public Task RemoveGameAsync(Guid collectionId, Guid gameId, CancellationToken cancellationToken = default) =>
        repository.RemoveGameAsync(collectionId, gameId, cancellationToken);

    public Task DeleteAsync(Guid collectionId, CancellationToken cancellationToken = default) =>
        repository.RemoveAsync(collectionId, cancellationToken);
}
