using GameHub.Core.Contracts;
using GameHub.Core.Domain;

namespace GameHub.Core.Services;

public sealed class NewsService(INewsProvider provider)
{
    public Task<IReadOnlyList<NewsArticle>> GetLatestAsync(IReadOnlyList<Game> games, CancellationToken cancellationToken = default) =>
        provider.GetLatestAsync(games, cancellationToken);
}
