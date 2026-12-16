using GameHub.Core.Contracts;
using GameHub.Core.Domain;

namespace GameHub.Core.Services;

public enum GameSort { Title, RecentlyPlayed, Playtime, DateAdded, ReleaseDate, Platform, Genre, UserRating }
public sealed record LibraryQuery(
    string? Search = null,
    bool? Installed = null,
    bool FavoritesOnly = false,
    string? PlatformId = null,
    string? Genre = null,
    GameSort Sort = GameSort.Title,
    bool Descending = false);

public sealed class LibraryService(IGameRepository repository)
{
    public async Task<IReadOnlyList<Game>> GetGamesAsync(LibraryQuery query, CancellationToken cancellationToken = default)
    {
        var games = await repository.GetAllAsync(cancellationToken);
        IEnumerable<Game> result = games;

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            result = result.Where(g =>
                g.Title.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                (g.Developer?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (g.Publisher?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (g.Genre?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false) ||
                (g.Description?.Contains(search, StringComparison.OrdinalIgnoreCase) ?? false) ||
                g.PlatformId.Contains(search, StringComparison.OrdinalIgnoreCase));
        }

        if (query.Installed is not null) result = result.Where(g => g.IsInstalled == query.Installed);
        if (query.FavoritesOnly) result = result.Where(g => g.IsFavorite);
        if (!string.IsNullOrWhiteSpace(query.PlatformId))
            result = result.Where(g => g.PlatformId.Equals(query.PlatformId, StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(query.Genre))
            result = result.Where(g => g.Genre?.Equals(query.Genre, StringComparison.OrdinalIgnoreCase) == true);

        result = query.Sort switch
        {
            GameSort.RecentlyPlayed => result.OrderBy(g => g.LastPlayedAtUtc is null).ThenByDescending(g => g.LastPlayedAtUtc),
            GameSort.Playtime => result.OrderByDescending(g => g.TotalPlaytimeSeconds),
            GameSort.DateAdded => result.OrderByDescending(g => g.AddedAtUtc),
            GameSort.ReleaseDate => result.OrderByDescending(g => g.ReleaseDate),
            GameSort.Platform => result.OrderBy(g => g.PlatformId).ThenBy(g => g.Title),
            GameSort.Genre => result.OrderBy(g => g.Genre).ThenBy(g => g.Title),
            GameSort.UserRating => result.OrderByDescending(g => g.UserRating.HasValue).ThenByDescending(g => g.UserRating).ThenBy(g => g.Title),
            _ => result.OrderBy(g => g.Title, StringComparer.OrdinalIgnoreCase)
        };

        if (query.Descending) result = result.Reverse();
        return result.ToArray();
    }

    public async Task<bool> AddDiscoveredGameAsync(DiscoveredGame discovered, CancellationToken cancellationToken = default)
    {
        var existing = await repository.GetAllAsync(cancellationToken);
        var existingGame = existing.FirstOrDefault(g =>
            g.PlatformId.Equals(discovered.PlatformId, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(g.PlatformGameId, discovered.PlatformGameId, StringComparison.OrdinalIgnoreCase));

        if (existingGame is not null)
        {
            // Refresh platform-owned facts while preserving user-managed metadata and artwork.
            existingGame.Rename(discovered.Title);
            existingGame.SetInstallation(discovered.InstallDirectory ?? existingGame.InstallDirectory, discovered.IsInstalled);
            if (!string.IsNullOrWhiteSpace(discovered.ExecutablePath))
            {
                existingGame.SetLaunchConfiguration(
                    discovered.ExecutablePath,
                    existingGame.WorkingDirectory ?? discovered.InstallDirectory,
                    existingGame.LaunchArguments);
            }

            await repository.UpdateAsync(existingGame, cancellationToken);
            return false;
        }

        var game = new Game(discovered.Title, discovered.ExecutablePath, discovered.InstallDirectory);
        game.SetPlatform(discovered.PlatformId, discovered.PlatformGameId);
        game.SetInstallation(discovered.InstallDirectory, discovered.IsInstalled);
        await repository.AddAsync(game, cancellationToken);
        return true;
    }
}
