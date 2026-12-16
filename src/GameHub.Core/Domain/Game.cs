namespace GameHub.Core.Domain;

public sealed class Game
{
    private Game() { }

    public Game(string title, string? executablePath = null, string? installDirectory = null)
    {
        Id = Guid.NewGuid();
        Rename(title);
        ExecutablePath = NormalizePath(executablePath);
        InstallDirectory = NormalizePath(installDirectory);
        AddedAtUtc = DateTimeOffset.UtcNow;
    }

    public Guid Id { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public string? Description { get; private set; }
    public string? Developer { get; private set; }
    public string? Publisher { get; private set; }
    public string? CoverPath { get; private set; }
    public string? ExecutablePath { get; private set; }
    public string? InstallDirectory { get; private set; }
    public string? LaunchArguments { get; private set; }
    public string? WorkingDirectory { get; private set; }
    public string? PlatformGameId { get; private set; }
    public string PlatformId { get; private set; } = "manual";
    public string? Genre { get; private set; }
    public DateOnly? ReleaseDate { get; private set; }
    public bool IsInstalled { get; private set; }
    public bool IsFavorite { get; private set; }
    public int? UserRating { get; private set; }
    public DateTimeOffset AddedAtUtc { get; private set; }
    public DateTimeOffset? LastPlayedAtUtc { get; private set; }
    public long TotalPlaytimeSeconds { get; private set; }

    public void Rename(string title)
    {
        if (string.IsNullOrWhiteSpace(title))
            throw new ArgumentException("Game title cannot be empty.", nameof(title));

        Title = title.Trim();
    }

    public void SetLaunchConfiguration(string? executablePath, string? workingDirectory, string? arguments)
    {
        ExecutablePath = NormalizePath(executablePath);
        WorkingDirectory = NormalizePath(workingDirectory);
        LaunchArguments = arguments?.Trim();
    }

    public void SetInstallation(string? installDirectory, bool installed)
    {
        InstallDirectory = NormalizePath(installDirectory);
        IsInstalled = installed;
    }

    public void SetPlatform(string platformId, string? platformGameId)
    {
        if (string.IsNullOrWhiteSpace(platformId))
            throw new ArgumentException("Platform id is required.", nameof(platformId));

        PlatformId = platformId.Trim().ToLowerInvariant();
        PlatformGameId = string.IsNullOrWhiteSpace(platformGameId) ? null : platformGameId.Trim();
    }

    public void SetMetadata(string? description, string? developer, string? publisher, string? genre, DateOnly? releaseDate)
    {
        Description = Clean(description);
        Developer = Clean(developer);
        Publisher = Clean(publisher);
        Genre = Clean(genre);
        ReleaseDate = releaseDate;
    }

    public void SetCover(string? path) => CoverPath = NormalizePath(path);
    public void SetFavorite(bool value) => IsFavorite = value;

    public void SetUserRating(int? rating)
    {
        if (rating is < 0 or > 10)
            throw new ArgumentOutOfRangeException(nameof(rating), "Rating must be between 0 and 10.");

        UserRating = rating;
    }

    public void RecordPlaytime(long seconds, DateTimeOffset playedAtUtc)
    {
        if (seconds < 0)
            throw new ArgumentOutOfRangeException(nameof(seconds));

        TotalPlaytimeSeconds = checked(TotalPlaytimeSeconds + seconds);
        if (LastPlayedAtUtc is null || playedAtUtc > LastPlayedAtUtc)
            LastPlayedAtUtc = playedAtUtc;
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string? NormalizePath(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        return Path.GetFullPath(value.Trim());
    }
}
