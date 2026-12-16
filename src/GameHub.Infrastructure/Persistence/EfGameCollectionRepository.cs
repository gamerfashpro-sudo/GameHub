using GameHub.Core.Contracts;
using GameHub.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace GameHub.Infrastructure.Persistence;

public sealed class EfGameCollectionRepository(IDbContextFactory<GameHubDbContext> contextFactory) : IGameCollectionRepository
{
    public async Task<IReadOnlyList<GameCollection>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await db.Collections.AsNoTracking().OrderBy(x => x.Name).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Game>> GetGamesAsync(Guid collectionId, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await db.CollectionGames.AsNoTracking()
            .Where(x => x.CollectionId == collectionId)
            .Join(db.Games.AsNoTracking(), membership => membership.GameId, game => game.Id, (_, game) => game)
            .OrderBy(game => game.Title)
            .ToListAsync(cancellationToken);
    }

    public async Task AddAsync(GameCollection collection, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        db.Collections.Add(collection);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task AddGameAsync(Guid collectionId, Guid gameId, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var collectionExists = await db.Collections.AnyAsync(x => x.Id == collectionId, cancellationToken);
        if (!collectionExists) throw new InvalidOperationException("The collection no longer exists.");
        var gameExists = await db.Games.AnyAsync(x => x.Id == gameId, cancellationToken);
        if (!gameExists) throw new InvalidOperationException("The selected game no longer exists.");
        var exists = await db.CollectionGames.AnyAsync(x => x.CollectionId == collectionId && x.GameId == gameId, cancellationToken);
        if (exists) return;

        db.CollectionGames.Add(new CollectionGame(collectionId, gameId));
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task RemoveGameAsync(Guid collectionId, Guid gameId, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var membership = await db.CollectionGames.FirstOrDefaultAsync(
            x => x.CollectionId == collectionId && x.GameId == gameId, cancellationToken);
        if (membership is null) return;
        db.CollectionGames.Remove(membership);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task RemoveAsync(Guid collectionId, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        var collection = await db.Collections.FirstOrDefaultAsync(x => x.Id == collectionId, cancellationToken);
        if (collection is null) return;
        db.Collections.Remove(collection);
        await db.SaveChangesAsync(cancellationToken);
    }
}
