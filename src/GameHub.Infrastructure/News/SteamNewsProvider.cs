using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using GameHub.Core.Contracts;
using GameHub.Core.Domain;

namespace GameHub.Infrastructure.News;

public sealed partial class SteamNewsProvider(HttpClient httpClient) : INewsProvider
{
    private static readonly TimeSpan CacheLifetime = TimeSpan.FromMinutes(5);
    private readonly ConcurrentDictionary<string, CacheEntry> _cache = new(StringComparer.Ordinal);

    public async Task<IReadOnlyList<NewsArticle>> GetLatestAsync(
        IReadOnlyList<Game> games,
        CancellationToken cancellationToken = default)
    {
        var steamGames = games
            .Where(game => game.PlatformId.Equals("steam", StringComparison.OrdinalIgnoreCase) &&
                           uint.TryParse(game.PlatformGameId, NumberStyles.None, CultureInfo.InvariantCulture, out _))
            .GroupBy(game => game.PlatformGameId!, StringComparer.Ordinal)
            .Select(group => group.First())
            .Take(12)
            .ToArray();

        if (steamGames.Length == 0) return Array.Empty<NewsArticle>();

        using var semaphore = new SemaphoreSlim(4, 4);
        var requests = steamGames.Select(async game =>
        {
            await semaphore.WaitAsync(cancellationToken);
            try
            {
                try { return await GetForGameAsync(game, cancellationToken); }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidOperationException or FormatException or ArgumentException)
                {
                    return Array.Empty<NewsArticle>();
                }
            }
            finally { semaphore.Release(); }
        });

        var results = await Task.WhenAll(requests);
        return results.SelectMany(result => result)
            .GroupBy(article => article.Id, StringComparer.Ordinal)
            .Select(group => group.First())
            .OrderByDescending(article => article.PublishedAtUtc)
            .Take(60)
            .ToArray();
    }

    private async Task<IReadOnlyList<NewsArticle>> GetForGameAsync(Game game, CancellationToken cancellationToken)
    {
        var appId = game.PlatformGameId!;
        if (_cache.TryGetValue(appId, out var cached) && DateTimeOffset.UtcNow - cached.FetchedAtUtc < CacheLifetime)
            return cached.Articles;

        var endpoint = $"https://api.steampowered.com/ISteamNews/GetNewsForApp/v2/?appid={Uri.EscapeDataString(appId)}&count=5&maxlength=500&format=json";
        using var response = await httpClient.GetAsync(endpoint, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);

        if (!TryGetProperty(document.RootElement, "appnews", out var appNews) ||
            !TryGetProperty(appNews, "newsitems", out var newsItems) ||
            newsItems.ValueKind != JsonValueKind.Array)
            return Array.Empty<NewsArticle>();

        var articles = new List<NewsArticle>();
        foreach (var item in newsItems.EnumerateArray())
        {
            var title = ReadString(item, "title");
            var urlText = ReadString(item, "url");
            var id = ReadString(item, "gid");
            var contents = ReadString(item, "contents");
            var timestamp = ReadInt64(item, "date");
            if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(urlText) || string.IsNullOrWhiteSpace(id) || timestamp <= 0)
                continue;
            if (!Uri.TryCreate(urlText, UriKind.Absolute, out var url) ||
                !(url.Scheme.Equals(Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) ||
                  url.Scheme.Equals(Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)))
                continue;

            var summary = StripMarkup(contents ?? string.Empty);
            if (summary.Length > 360) summary = summary[..357].TrimEnd() + "…";
            articles.Add(new NewsArticle(
                id,
                game.Title,
                "Steam News",
                title.Trim(),
                summary,
                url,
                DateTimeOffset.FromUnixTimeSeconds(timestamp)));
        }

        var result = articles.ToArray();
        _cache[appId] = new CacheEntry(DateTimeOffset.UtcNow, result);
        return result;
    }

    private static bool TryGetProperty(JsonElement element, string name, out JsonElement value)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                if (property.NameEquals(name))
                {
                    value = property.Value;
                    return true;
                }
            }
        }
        value = default;
        return false;
    }

    private static string? ReadString(JsonElement element, string name) =>
        TryGetProperty(element, name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static long ReadInt64(JsonElement element, string name) =>
        TryGetProperty(element, name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number) ? number : 0;

    private static string StripMarkup(string html)
    {
        var withoutTags = HtmlTagRegex().Replace(html, " ");
        return WebUtility.HtmlDecode(WhitespaceRegex().Replace(withoutTags, " ")).Trim();
    }

    [GeneratedRegex("<[^>]+>", RegexOptions.Compiled)]
    private static partial Regex HtmlTagRegex();

    [GeneratedRegex("\\s+", RegexOptions.Compiled)]
    private static partial Regex WhitespaceRegex();

    private sealed record CacheEntry(DateTimeOffset FetchedAtUtc, IReadOnlyList<NewsArticle> Articles);
}
