using GameHub.Core.Contracts;
using GameHub.Core.Domain;
using GameHub.Core.Services;
using Xunit;

namespace GameHub.Tests;

public sealed class LibraryServiceTests
{
    [Fact]
    public async Task Query_FiltersBySearchAndFavorite()
    {
        var repository = new InMemoryGameRepository();
        var favorite = new Game("Starfield");
        favorite.SetFavorite(true);
        await repository.AddAsync(favorite);
        await repository.AddAsync(new Game("Stardew Valley"));
        await repository.AddAsync(new Game("Control"));

        var service = new LibraryService(repository);
        var result = await service.GetGamesAsync(new LibraryQuery(Search: "star", FavoritesOnly: true));

        Assert.Single(result);
        Assert.Equal("Starfield", result[0].Title);
    }

    [Fact]
    public async Task Query_SearchIncludesDeveloperPublisherGenreDescriptionAndPlatform()
    {
        var repository = new InMemoryGameRepository();
        var game = new Game("Unknown Title");
        game.SetMetadata("A story about space exploration", "Northstar Studio", "Orbit Publishing", "Science Fiction", null);
        game.SetPlatform("steam", "42");
        await repository.AddAsync(game);

        var service = new LibraryService(repository);

        Assert.Single(await service.GetGamesAsync(new LibraryQuery(Search: "Northstar")));
        Assert.Single(await service.GetGamesAsync(new LibraryQuery(Search: "Orbit")));
        Assert.Single(await service.GetGamesAsync(new LibraryQuery(Search: "Science Fiction")));
        Assert.Single(await service.GetGamesAsync(new LibraryQuery(Search: "space exploration")));
        Assert.Single(await service.GetGamesAsync(new LibraryQuery(Search: "steam")));
    }

    [Fact]
    public async Task Query_FiltersByGenreCaseInsensitively()
    {
        var repository = new InMemoryGameRepository();
        var rolePlaying = new Game("Example RPG");
        rolePlaying.SetMetadata(null, null, null, "Role-playing", null);
        await repository.AddAsync(rolePlaying);
        await repository.AddAsync(new Game("Platformer"));

        var service = new LibraryService(repository);
        var result = await service.GetGamesAsync(new LibraryQuery(Genre: "ROLE-PLAYING"));

        Assert.Single(result);
        Assert.Equal("Example RPG", result[0].Title);
    }

    [Fact]
    public async Task Query_SortsRecentlyPlayedWithNewestFirst()
    {
        var repository = new InMemoryGameRepository();
        var older = new Game("Older");
        older.RecordPlaytime(60, DateTimeOffset.UtcNow.AddDays(-2));
        var newer = new Game("Newer");
        newer.RecordPlaytime(60, DateTimeOffset.UtcNow.AddHours(-2));
        await repository.AddAsync(older);
        await repository.AddAsync(newer);

        var service = new LibraryService(repository);
        var result = await service.GetGamesAsync(new LibraryQuery(Sort: GameSort.RecentlyPlayed));

        Assert.Equal(new[] { "Newer", "Older" }, result.Select(game => game.Title));
    }

    [Fact]
    public async Task Query_SortsPlaytimeWithLongestFirst()
    {
        var repository = new InMemoryGameRepository();
        var shortSession = new Game("Short");
        shortSession.RecordPlaytime(60, DateTimeOffset.UtcNow);
        var longSession = new Game("Long");
        longSession.RecordPlaytime(600, DateTimeOffset.UtcNow);
        await repository.AddAsync(shortSession);
        await repository.AddAsync(longSession);

        var service = new LibraryService(repository);
        var result = await service.GetGamesAsync(new LibraryQuery(Sort: GameSort.Playtime));

        Assert.Equal(new[] { "Long", "Short" }, result.Select(game => game.Title));
    }

    [Fact]
    public async Task Query_SortsRatedGamesBeforeUnratedGames()
    {
        var repository = new InMemoryGameRepository();
        var unrated = new Game("Unrated");
        var lower = new Game("Lower rated");
        lower.SetUserRating(5);
        var higher = new Game("Higher rated");
        higher.SetUserRating(9);
        await repository.AddAsync(unrated);
        await repository.AddAsync(lower);
        await repository.AddAsync(higher);

        var service = new LibraryService(repository);
        var result = await service.GetGamesAsync(new LibraryQuery(Sort: GameSort.UserRating));

        Assert.Equal(new[] { "Higher rated", "Lower rated", "Unrated" }, result.Select(game => game.Title));
    }

    [Fact]
    public async Task AddDiscoveredGame_DeduplicatesPlatformIdentity()
    {
        var repository = new InMemoryGameRepository();
        var service = new LibraryService(repository);
        var discovered = new DiscoveredGame("steam", "123", "Example", null, null, true);

        Assert.True(await service.AddDiscoveredGameAsync(discovered));
        Assert.False(await service.AddDiscoveredGameAsync(discovered));
        Assert.Single(await repository.GetAllAsync());
    }

    [Fact]
    public async Task AddDiscoveredGame_RefreshesPlatformFactsWithoutErasingUserData()
    {
        var repository = new InMemoryGameRepository();
        var existing = new Game("Old title");
        existing.SetPlatform("steam", "456");
        existing.SetInstallation(null, false);
        existing.SetMetadata("My notes", "My developer", null, "RPG", null);
        existing.SetCover(Path.Combine(Path.GetTempPath(), "custom-cover.png"));
        existing.SetLaunchConfiguration(null, null, "-novid");
        await repository.AddAsync(existing);

        var service = new LibraryService(repository);
        var wasAdded = await service.AddDiscoveredGameAsync(
            new DiscoveredGame("steam", "456", "Updated title", "/games/example", "/games/example/game.exe", true));

        var saved = await repository.GetByIdAsync(existing.Id);
        Assert.False(wasAdded);
        Assert.Equal("Updated title", saved!.Title);
        Assert.True(saved.IsInstalled);
        Assert.Equal(Path.GetFullPath("/games/example/game.exe"), saved.ExecutablePath);
        Assert.Equal("My notes", saved.Description);
        Assert.Equal("My developer", saved.Developer);
        Assert.Equal("RPG", saved.Genre);
        Assert.EndsWith("custom-cover.png", saved.CoverPath);
        Assert.Equal("-novid", saved.LaunchArguments);
        Assert.Single(await repository.GetAllAsync());
    }

    [Fact]
    public async Task Recommendations_ExplainGenreAffinityAndPrioritizeUnplayedGames()
    {
        var repository = new InMemoryGameRepository();
        var favorite = new Game("Favorite RPG");
        favorite.SetMetadata(null, null, null, "RPG", null);
        favorite.SetFavorite(true);
        await repository.AddAsync(favorite);

        var unplayed = new Game("New RPG");
        unplayed.SetMetadata(null, null, null, "RPG", null);
        unplayed.SetInstallation(null, false);
        await repository.AddAsync(unplayed);

        var unrelated = new Game("Strategy Game");
        unrelated.SetMetadata(null, null, null, "Strategy", null);
        await repository.AddAsync(unrelated);

        var service = new RecommendationService(repository);
        var recommendations = await service.GetRecommendationsAsync();

        var recommendation = Assert.Single(recommendations);
        Assert.Equal(unplayed.Id, recommendation.Game.Id);
        Assert.Contains("favor RPG games", recommendation.Reason, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("haven't played", recommendation.Reason, StringComparison.OrdinalIgnoreCase);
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
