using GameHub.Core.Domain;
using GameHub.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace GameHub.Tests;

public sealed class DatabaseBackupServiceTests
{
    [Fact]
    public async Task RestoreBackup_RestoresSnapshotAndCreatesSafetyBackup()
    {
        var directory = Path.Combine(Path.GetTempPath(), "GameHub.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var databasePath = Path.Combine(directory, "gamehub.db");
        var backupPath = Path.Combine(directory, "external-backup.db");
        var options = new DbContextOptionsBuilder<GameHubDbContext>()
            .UseSqlite($"Data Source={databasePath};Pooling=False;Foreign Keys=True")
            .Options;
        var factory = new TestContextFactory(options);

        try
        {
            await GameHubDatabaseInitializer.InitializeAsync(factory);
            await using (var db = await factory.CreateDbContextAsync())
            {
                db.Games.Add(new Game("Snapshot game"));
                await db.SaveChangesAsync();
            }

            var backupService = new DatabaseBackupService(
                databasePath,
                Path.Combine(directory, "automatic-backups"),
                factory);
            await backupService.CreateBackupAsync(backupPath);

            await using (var db = await factory.CreateDbContextAsync())
            {
                db.Games.Add(new Game("Temporary game"));
                await db.SaveChangesAsync();
            }

            var safetyBackup = await backupService.RestoreBackupAsync(backupPath);

            await using var restored = await factory.CreateDbContextAsync();
            var games = await restored.Games.AsNoTracking().Select(game => game.Title).ToArrayAsync();
            Assert.Equal(new[] { "Snapshot game" }, games);
            Assert.True(File.Exists(safetyBackup));
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }


    [Fact]
    public async Task RestoreBackup_RejectsInvalidFileWithoutChangingActiveDatabase()
    {
        var directory = Path.Combine(Path.GetTempPath(), "GameHub.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var databasePath = Path.Combine(directory, "gamehub.db");
        var invalidBackupPath = Path.Combine(directory, "not-a-backup.db");
        var options = new DbContextOptionsBuilder<GameHubDbContext>()
            .UseSqlite($"Data Source={databasePath};Pooling=False;Foreign Keys=True")
            .Options;
        var factory = new TestContextFactory(options);

        try
        {
            await GameHubDatabaseInitializer.InitializeAsync(factory);
            await using (var db = await factory.CreateDbContextAsync())
            {
                db.Games.Add(new Game("Must remain"));
                await db.SaveChangesAsync();
            }
            await File.WriteAllTextAsync(invalidBackupPath, "not a sqlite database");

            var backupService = new DatabaseBackupService(
                databasePath,
                Path.Combine(directory, "automatic-backups"),
                factory);

            await Assert.ThrowsAnyAsync<Exception>(() => backupService.RestoreBackupAsync(invalidBackupPath));

            await using var verify = await factory.CreateDbContextAsync();
            Assert.Equal(new[] { "Must remain" }, await verify.Games.AsNoTracking().Select(game => game.Title).ToArrayAsync());
            Assert.Empty(Directory.Exists(Path.Combine(directory, "automatic-backups"))
                ? Directory.EnumerateFiles(Path.Combine(directory, "automatic-backups"))
                : Array.Empty<string>());
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task CreateBackup_AtomicallyReplacesExistingBackup()
    {
        var directory = Path.Combine(Path.GetTempPath(), "GameHub.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var databasePath = Path.Combine(directory, "gamehub.db");
        var backupPath = Path.Combine(directory, "existing-backup.db");
        var options = new DbContextOptionsBuilder<GameHubDbContext>()
            .UseSqlite($"Data Source={databasePath};Pooling=False;Foreign Keys=True")
            .Options;
        var factory = new TestContextFactory(options);

        try
        {
            await GameHubDatabaseInitializer.InitializeAsync(factory);
            const string originalContents = "previous known-good backup";
            await File.WriteAllTextAsync(backupPath, originalContents);
            var backupService = new DatabaseBackupService(
                databasePath,
                Path.Combine(directory, "automatic-backups"),
                factory);
            await backupService.CreateBackupAsync(backupPath);
            Assert.NotEqual(originalContents, await File.ReadAllTextAsync(backupPath));
            Assert.False(Directory.EnumerateFiles(directory, "existing-backup.db.tmp-*").Any());
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }


    [Fact]
    public async Task RestoreBackup_RejectsActiveDatabaseAsItsOwnSource()
    {
        var directory = Path.Combine(Path.GetTempPath(), "GameHub.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var databasePath = Path.Combine(directory, "gamehub.db");
        var options = new DbContextOptionsBuilder<GameHubDbContext>()
            .UseSqlite($"Data Source={databasePath};Pooling=False;Foreign Keys=True")
            .Options;
        var factory = new TestContextFactory(options);

        try
        {
            await GameHubDatabaseInitializer.InitializeAsync(factory);
            var backupService = new DatabaseBackupService(
                databasePath,
                Path.Combine(directory, "automatic-backups"),
                factory);

            await Assert.ThrowsAsync<InvalidOperationException>(
                () => backupService.RestoreBackupAsync(databasePath));
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task CreateBackup_CancellationDoesNotReplaceExistingDestination()
    {
        var directory = Path.Combine(Path.GetTempPath(), "GameHub.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var databasePath = Path.Combine(directory, "gamehub.db");
        var backupPath = Path.Combine(directory, "existing-backup.db");
        var options = new DbContextOptionsBuilder<GameHubDbContext>()
            .UseSqlite($"Data Source={databasePath};Pooling=False;Foreign Keys=True")
            .Options;
        var factory = new TestContextFactory(options);

        try
        {
            await GameHubDatabaseInitializer.InitializeAsync(factory);
            const string originalContents = "known-good destination";
            await File.WriteAllTextAsync(backupPath, originalContents);
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            var backupService = new DatabaseBackupService(
                databasePath,
                Path.Combine(directory, "automatic-backups"),
                factory);

            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => backupService.CreateBackupAsync(backupPath, cancellation.Token));
            Assert.Equal(originalContents, await File.ReadAllTextAsync(backupPath));
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    private sealed class TestContextFactory(DbContextOptions<GameHubDbContext> options) : IDbContextFactory<GameHubDbContext>
    {
        public GameHubDbContext CreateDbContext() => new(options);

        public Task<GameHubDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(CreateDbContext());
        }
    }
}
