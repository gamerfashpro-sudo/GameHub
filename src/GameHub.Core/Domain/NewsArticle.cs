namespace GameHub.Core.Domain;

public sealed record NewsArticle(
    string Id,
    string GameTitle,
    string Source,
    string Title,
    string Summary,
    Uri Url,
    DateTimeOffset PublishedAtUtc);
