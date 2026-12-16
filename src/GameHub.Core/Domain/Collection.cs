namespace GameHub.Core.Domain;

public sealed class GameCollection
{
    private GameCollection() { }

    public GameCollection(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Collection name cannot be empty.", nameof(name));

        Id = Guid.NewGuid();
        Name = name.Trim();
        CreatedAtUtc = DateTimeOffset.UtcNow;
    }

    public Guid Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string? Description { get; private set; }
    public DateTimeOffset CreatedAtUtc { get; private set; }

    public void Rename(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Collection name cannot be empty.", nameof(name));

        Name = name.Trim();
    }

    public void SetDescription(string? description) =>
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
}

public sealed class CollectionGame
{
    private CollectionGame() { }

    public CollectionGame(Guid collectionId, Guid gameId)
    {
        if (collectionId == Guid.Empty || gameId == Guid.Empty)
            throw new ArgumentException("Collection and game identifiers are required.");

        CollectionId = collectionId;
        GameId = gameId;
    }

    public Guid CollectionId { get; private set; }
    public Guid GameId { get; private set; }
}
