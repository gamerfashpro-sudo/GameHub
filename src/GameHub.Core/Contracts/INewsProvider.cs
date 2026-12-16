using GameHub.Core.Domain;

namespace GameHub.Core.Contracts;

public interface INewsProvider
{
    Task<IReadOnlyList<NewsArticle>> GetLatestAsync(IReadOnlyList<Game> games, CancellationToken cancellationToken = default);
}
