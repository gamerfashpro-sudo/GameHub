using GameHub.Core.Contracts;
using GameHub.Core.Domain;
using Microsoft.EntityFrameworkCore;

namespace GameHub.Infrastructure.Persistence;

public sealed class EfPlaySessionRepository(IDbContextFactory<GameHubDbContext> contextFactory) : IPlaySessionRepository
{
    public async Task AddAsync(PlaySession session, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        db.PlaySessions.Add(session);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateAsync(PlaySession session, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        db.PlaySessions.Update(session);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task CompleteWithGameAsync(PlaySession session, Game game, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        db.PlaySessions.Update(session);
        db.Games.Update(game);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task AddManualWithGameAsync(PlaySession session, Game game, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        db.PlaySessions.Add(session);
        db.Games.Update(game);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<PlaySession>> GetOpenSessionsAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        return await db.PlaySessions.AsNoTracking()
            .Where(session => session.EndedAtUtc == null)
            .ToListAsync(cancellationToken);
    }
}
