using Microsoft.EntityFrameworkCore;

namespace GameHub.Infrastructure.Persistence;

public static class GameHubDatabaseInitializer
{
    public static async Task InitializeAsync(
        IDbContextFactory<GameHubDbContext> contextFactory,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
        await db.Database.EnsureCreatedAsync(cancellationToken);
        await db.Database.OpenConnectionAsync(cancellationToken);

        // EnsureCreated does not evolve an existing database. Apply small, additive,
        // idempotent schema upgrades before any repository starts querying the model.
        var gameColumns = await ReadColumnsAsync(db, "Games", cancellationToken);
        if (!gameColumns.Contains("UserRating"))
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE Games ADD COLUMN UserRating INTEGER NULL;", cancellationToken);

        var sessionColumns = await ReadColumnsAsync(db, "PlaySessions", cancellationToken);
        if (!sessionColumns.Contains("ProcessId"))
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE PlaySessions ADD COLUMN ProcessId INTEGER NULL;", cancellationToken);
        if (!sessionColumns.Contains("ProcessStartedAtUtc"))
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE PlaySessions ADD COLUMN ProcessStartedAtUtc TEXT NULL;", cancellationToken);
        if (!sessionColumns.Contains("WasInterrupted"))
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE PlaySessions ADD COLUMN WasInterrupted INTEGER NOT NULL DEFAULT 0;", cancellationToken);
        if (!sessionColumns.Contains("IsManualCorrection"))
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE PlaySessions ADD COLUMN IsManualCorrection INTEGER NOT NULL DEFAULT 0;", cancellationToken);

        await db.Database.ExecuteSqlRawAsync("CREATE INDEX IF NOT EXISTS IX_PlaySessions_ProcessId ON PlaySessions(ProcessId);", cancellationToken);
    }

    private static async Task<HashSet<string>> ReadColumnsAsync(
        GameHubDbContext db,
        string tableName,
        CancellationToken cancellationToken)
    {
        var columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.CommandText = $"PRAGMA table_info('{tableName}');";
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
            columns.Add(reader.GetString(1));
        return columns;
    }
}
