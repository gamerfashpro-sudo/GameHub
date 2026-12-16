using GameHub.Core.Contracts;
using GameHub.Core.Domain;

namespace GameHub.Core.Services;

public sealed record GameRecommendation(Game Game, int Score, string Reason);

/// <summary>
/// Produces explainable recommendations from the user's own library. It does not
/// invent external titles or infer preferences when the library has no useful metadata.
/// </summary>
public sealed class RecommendationService(IGameRepository repository)
{
    public async Task<IReadOnlyList<GameRecommendation>> GetRecommendationsAsync(
        CancellationToken cancellationToken = default)
    {
        var games = await repository.GetAllAsync(cancellationToken);
        var preferenceSources = games
            .Where(game => !string.IsNullOrWhiteSpace(game.Genre) &&
                           (game.IsFavorite || game.UserRating >= 8 || game.TotalPlaytimeSeconds >= 7_200))
            .ToArray();

        var genrePreferences = preferenceSources
            .GroupBy(game => game.Genre!.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                group => group.Key,
                group => new GenrePreference(
                    group.Sum(game => (game.IsFavorite ? 4 : 0) +
                                      (game.UserRating is >= 8 ? 3 : 0) +
                                      (game.TotalPlaytimeSeconds >= 7_200 ? 2 : 0)),
                    group.Count(game => game.IsFavorite),
                    group.Count(game => game.UserRating is >= 8),
                    group.Count(game => game.TotalPlaytimeSeconds >= 7_200)),
                StringComparer.OrdinalIgnoreCase);

        var recommendations = games
            .Where(game => !game.IsFavorite && game.UserRating is not >= 8 &&
                           game.TotalPlaytimeSeconds < 7_200 && !string.IsNullOrWhiteSpace(game.Genre))
            .Select(game =>
            {
                genrePreferences.TryGetValue(game.Genre!.Trim(), out var preference);
                var affinity = preference?.Weight ?? 0;
                var score = affinity + (game.TotalPlaytimeSeconds == 0 ? 2 : 0) + (game.IsInstalled ? 1 : 0);
                return (Game: game, Preference: preference, Score: score);
            })
            .Where(item => item.Preference is not null && item.Score > 0)
            .OrderByDescending(item => item.Score)
            .ThenBy(item => item.Game.TotalPlaytimeSeconds)
            .ThenBy(item => item.Game.Title, StringComparer.OrdinalIgnoreCase)
            .Take(12)
            .Select(item => new GameRecommendation(
                item.Game,
                item.Score,
                BuildReason(item.Game, item.Preference!)))
            .ToArray();

        if (recommendations.Length > 0) return recommendations;

        // If there is no preference signal, show unplayed library entries as neutral
        // discovery prompts rather than pretending they match a known taste profile.
        return games
            .Where(game => !game.IsFavorite && game.TotalPlaytimeSeconds == 0 && !string.IsNullOrWhiteSpace(game.Genre))
            .OrderByDescending(game => game.AddedAtUtc)
            .Take(8)
            .Select(game => new GameRecommendation(
                game,
                1,
                "Not played yet. A fresh pick from your own library."))
            .ToArray();
    }

    private static string BuildReason(Game game, GenrePreference preference)
    {
        var reasons = new List<string>();
        if (preference.FavoriteCount > 0)
            reasons.Add($"You favor {game.Genre} games.");
        else if (preference.HighRatingCount > 0)
            reasons.Add($"You rated other {game.Genre} games highly.");
        else if (preference.LongPlaytimeCount > 0)
            reasons.Add($"You spend more time in {game.Genre} games.");

        if (game.TotalPlaytimeSeconds == 0)
            reasons.Add("You haven't played this one yet.");
        else if (game.TotalPlaytimeSeconds < 3_600)
            reasons.Add("You have barely explored it.");

        return string.Join(" ", reasons);
    }

    private sealed record GenrePreference(int Weight, int FavoriteCount, int HighRatingCount, int LongPlaytimeCount);
}
