using GameHub.Core.Contracts;
using GameHub.Core.Domain;
using GameHub.Core.Services;
using Xunit;

namespace GameHub.Tests;

public sealed class GameCollectionServiceTests
{
    [Fact]
    public async Task Create_RejectsDuplicateNamesIgnoringCase()
    {
        var repository = new InMemoryCollectionRepository();
        var gameRepository = new InMemoryGameRepository();
        var service = new GameCollectionService(repository, gameRepository);

        await service.CreateAsync("RPGs");

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.CreateAsync("rpgs"));
    }

    [Fact]
    public async Task AddGame_IsIdempotentAndDoesNotDuplicateMembership()
    {
        var collectionRepository = new InMemoryCollectionRepository();
        var gameRepository = new InMemoryGameRepository();
        var game = new Game("Example");
        await gameRepository.AddAsync(game);
        collectionRepository.Games.Add(game);
        var service = new GameCollectionService(collectionRepository, gameRepository);
        var collection = await service.CreateAsync("Favorites");

        await service.AddGameAsync(collection.Id, game.Id);
        await service.AddGameAsync(collection.Id, game.Id);

        Assert.Single(await service.GetGamesAsync(collection.Id));
    }

    private sealed class InMemoryCollectionRepository : IGameCollectionRepository
    {
        private readonly List<GameCollection> _collections = [];
        private readonly List<CollectionGame> _memberships = [];
        public List<Game> Games { get; } = [];

        public Task<IReadOnlyList<GameCollection>> GetAllAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<GameCollection>>(_collections.ToArray());

        public Task<IReadOnlyList<Game>> GetGamesAsync(Guid collectionId, CancellationToken cancellationToken = default)
        {
            var ids = _memberships.Where(x => x.CollectionId == collectionId).Select(x => x.GameId).ToHashSet();
            return Task.FromResult<IReadOnlyList<Game>>(Games.Where(x => ids.Contains(x.Id)).ToArray());
        }

        public Task AddAsync(GameCollection collection, CancellationToken cancellationToken = default)
        {
            _collections.Add(collection);
            return Task.CompletedTask;
        }

        public Task AddGameAsync(Guid collectionId, Guid gameId, CancellationToken cancellationToken = default)
        {
            if (!_collections.Any(x => x.Id == collectionId)) throw new InvalidOperationException();
            if (!_memberships.Any(x => x.CollectionId == collectionId && x.GameId == gameId))
                _memberships.Add(new CollectionGame(collectionId, gameId));
            return Task.CompletedTask;
        }

        public Task RemoveGameAsync(Guid collectionId, Guid gameId, CancellationToken cancellationToken = default)
        {
            _memberships.RemoveAll(x => x.CollectionId == collectionId && x.GameId == gameId);
            return Task.CompletedTask;
        }

        public Task RemoveAsync(Guid collectionId, CancellationToken cancellationToken = default)
        {
            _collections.RemoveAll(x => x.Id == collectionId);
            _memberships.RemoveAll(x => x.CollectionId == collectionId);
            return Task.CompletedTask;
        }
    }

    private sealed class InMemoryGameRepository : IGameRepository
    {
        private readonly List<Game> _games = [];
        public Task<IReadOnlyList<Game>> GetAllAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<Game>>(_games.ToArray());
        public Task<Game?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
            Task.FromResult(_games.FirstOrDefault(x => x.Id == id));
        public Task AddAsync(Game game, CancellationToken cancellationToken = default)
        {
            _games.Add(game);
            return Task.CompletedTask;
        }
        public Task UpdateAsync(Game game, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task RemoveAsync(Guid id, CancellationToken cancellationToken = default)
        {
            _games.RemoveAll(x => x.Id == id);
            return Task.CompletedTask;
        }
    }
}
