using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace GameHub.Infrastructure.Persistence;

public sealed class DatabaseBackupService
{
    private readonly string _databasePath;
    private readonly string _backupDirectory;
    private readonly IDbContextFactory<GameHubDbContext> _contextFactory;
    private readonly SemaphoreSlim _gate = new(1, 1);

    public DatabaseBackupService(
        string databasePath,
        string backupDirectory,
        IDbContextFactory<GameHubDbContext> contextFactory)
    {
        _databasePath = Path.GetFullPath(databasePath);
        _backupDirectory = Path.GetFullPath(backupDirectory);
        _contextFactory = contextFactory;
    }

    public async Task CreateBackupAsync(string destinationPath, CancellationToken cancellationToken = default)
    {
        var destination = NormalizeDestination(destinationPath);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            await CreateBackupCoreAsync(destination, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Validates the selected backup, creates a safety copy of the current database,
    /// then replaces the database file and reapplies additive schema upgrades.
    /// </summary>
    public async Task<string> RestoreBackupAsync(string backupPath, CancellationToken cancellationToken = default)
    {
        var sourcePath = Path.GetFullPath(backupPath);
        if (!File.Exists(sourcePath)) throw new FileNotFoundException("The selected backup file does not exist.", sourcePath);
        if (PathsEqual(sourcePath, _databasePath))
            throw new InvalidOperationException("The active GameHub database cannot be restored as its own backup.");

        await _gate.WaitAsync(cancellationToken);
        string? temporaryPath = null;
        try
        {
            await ValidateDatabaseFileAsync(sourcePath, cancellationToken);
            Directory.CreateDirectory(_backupDirectory);

            var safetyBackup = Path.Combine(
                _backupDirectory,
                $"before-restore-{DateTimeOffset.UtcNow:yyyyMMdd-HHmmss-fff}-{Guid.NewGuid():N}.db");
            await CreateBackupCoreAsync(safetyBackup, cancellationToken);

            temporaryPath = _databasePath + ".restore-tmp";
            if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
            File.Copy(sourcePath, temporaryPath, overwrite: false);
            await ValidateDatabaseFileAsync(temporaryPath, cancellationToken);

            cancellationToken.ThrowIfCancellationRequested();
            var databaseReplaced = false;
            try
            {
                SqliteConnection.ClearAllPools();
                for (var attempt = 0; ; attempt++)
                {
                    try
                    {
                        var stagedRestorePath = temporaryPath
                            ?? throw new InvalidOperationException("The staged restore file is unavailable.");
                        File.Move(stagedRestorePath, _databasePath, overwrite: true);
                        temporaryPath = null;
                        databaseReplaced = true;
                        break;
                    }
                    catch (IOException) when (attempt < 14)
                    {
                        // A short-lived library query may still hold a pooled connection.
                        await Task.Delay(TimeSpan.FromMilliseconds(200), cancellationToken);
                        SqliteConnection.ClearAllPools();
                    }
                }

                DeleteSqliteSidecar(_databasePath + "-wal");
                DeleteSqliteSidecar(_databasePath + "-shm");
                await GameHubDatabaseInitializer.InitializeAsync(_contextFactory, cancellationToken);
                return safetyBackup;
            }
            catch (Exception restoreException) when (databaseReplaced)
            {
                // Any failure after the atomic file swap (including cancellation or
                // sidecar cleanup) must put the previous database back.
                try
                {
                    await RestoreFileWithoutCancellationAsync(safetyBackup);
                }
                catch (Exception rollbackException)
                {
                    throw new AggregateException(
                        $"Restore failed and automatic rollback also failed. The original database backup remains at: {safetyBackup}",
                        restoreException,
                        rollbackException);
                }

                if (restoreException is OperationCanceledException)
                    throw;
                throw new InvalidOperationException(
                    $"The selected backup could not be restored. The previous database has been restored. A safety copy is also available at: {safetyBackup}",
                    restoreException);
            }
        }
        finally
        {
            if (temporaryPath is not null && File.Exists(temporaryPath))
            {
                try { File.Delete(temporaryPath); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            _gate.Release();
        }
    }

    private async Task CreateBackupCoreAsync(string destinationPath, CancellationToken cancellationToken)
    {
        if (!File.Exists(_databasePath))
            throw new FileNotFoundException("The GameHub database has not been created yet.", _databasePath);
        if (PathsEqual(destinationPath, _databasePath))
            throw new InvalidOperationException("The backup destination must be different from the active database.");

        var directory = Path.GetDirectoryName(destinationPath);
        if (!string.IsNullOrWhiteSpace(directory)) Directory.CreateDirectory(directory);
        var temporaryDestination = destinationPath + ".tmp-" + Guid.NewGuid().ToString("N");

        var sourceConnectionString = new SqliteConnectionStringBuilder
        {
            DataSource = _databasePath,
            Mode = SqliteOpenMode.ReadWrite,
            Pooling = false,
            ForeignKeys = true
        }.ToString();
        var destinationConnectionString = new SqliteConnectionStringBuilder
        {
            DataSource = temporaryDestination,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false,
            ForeignKeys = true
        }.ToString();

        try
        {
            await using (var source = new SqliteConnection(sourceConnectionString))
            await using (var destination = new SqliteConnection(destinationConnectionString))
            {
                await source.OpenAsync(cancellationToken);
                await destination.OpenAsync(cancellationToken);
                source.BackupDatabase(destination);
                await ValidateOpenConnectionAsync(destination, cancellationToken);
            }

            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporaryDestination, destinationPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryDestination))
            {
                try { File.Delete(temporaryDestination); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }

    private async Task RestoreFileWithoutCancellationAsync(string backupPath)
    {
        var rollbackPath = _databasePath + ".rollback-tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            File.Copy(backupPath, rollbackPath, overwrite: false);
            SqliteConnection.ClearAllPools();
            File.Move(rollbackPath, _databasePath, overwrite: true);
            DeleteSqliteSidecar(_databasePath + "-wal");
            DeleteSqliteSidecar(_databasePath + "-shm");
            await ValidateDatabaseFileAsync(_databasePath, CancellationToken.None);
        }
        finally
        {
            if (File.Exists(rollbackPath))
            {
                try { File.Delete(rollbackPath); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }

    private static async Task ValidateDatabaseFileAsync(string path, CancellationToken cancellationToken)
    {
        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false
        }.ToString();
        await using var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await ValidateOpenConnectionAsync(connection, cancellationToken);
    }

    private static async Task ValidateOpenConnectionAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        await using (var integrity = connection.CreateCommand())
        {
            integrity.CommandText = "PRAGMA integrity_check;";
            var result = Convert.ToString(await integrity.ExecuteScalarAsync(cancellationToken));
            if (!string.Equals(result, "ok", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"SQLite integrity check failed: {result ?? "no result"}.");
        }

        await using var schema = connection.CreateCommand();
        schema.CommandText = """
            SELECT COUNT(*)
            FROM sqlite_master
            WHERE type = 'table'
              AND name IN ('Games', 'Collections', 'CollectionGames', 'PlaySessions');
            """;
        var tableCount = Convert.ToInt32(await schema.ExecuteScalarAsync(cancellationToken));
        if (tableCount != 4)
            throw new InvalidDataException("The selected file is not a complete GameHub database backup.");
    }

    private string NormalizeDestination(string destinationPath)
    {
        if (string.IsNullOrWhiteSpace(destinationPath))
            throw new ArgumentException("A backup destination is required.", nameof(destinationPath));
        var destination = Path.GetFullPath(destinationPath);
        if (PathsEqual(destination, _databasePath))
            throw new InvalidOperationException("The backup destination must be different from the active database.");
        return destination;
    }

    private static bool PathsEqual(string left, string right) =>
        string.Equals(Path.GetFullPath(left), Path.GetFullPath(right), StringComparison.OrdinalIgnoreCase);

    private static void DeleteSqliteSidecar(string path)
    {
        if (File.Exists(path)) File.Delete(path);
    }
}
