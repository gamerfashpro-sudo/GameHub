using System.Text.Json;

namespace GameHub.Infrastructure.Persistence;

public sealed record UserPreferences(
    int Version = 1,
    string View = "Grid",
    string Sort = "Title",
    string? PlatformId = null,
    string? Genre = null,
    string Search = "",
    bool InstalledOnly = false,
    bool FavoritesOnly = false,
    string Theme = "System");

public sealed class UserPreferencesService(string preferencesPath)
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string _preferencesPath = Path.GetFullPath(preferencesPath);
    private readonly SemaphoreSlim _gate = new(1, 1);

    public async Task<UserPreferences> LoadAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (!File.Exists(_preferencesPath)) return new UserPreferences();
            await using var stream = new FileStream(_preferencesPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            var preferences = await JsonSerializer.DeserializeAsync<UserPreferences>(stream, JsonOptions, cancellationToken);
            return Normalize(preferences ?? new UserPreferences());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return new UserPreferences();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SaveAsync(UserPreferences preferences, CancellationToken cancellationToken = default)
    {
        var normalized = Normalize(preferences);
        var directory = Path.GetDirectoryName(_preferencesPath);
        if (!string.IsNullOrWhiteSpace(directory)) Directory.CreateDirectory(directory);
        var temporaryPath = _preferencesPath + ".tmp";

        await _gate.WaitAsync(cancellationToken);
        try
        {
            await using (var stream = new FileStream(temporaryPath, FileMode.Create, FileAccess.Write, FileShare.None, 4096, useAsync: true))
            {
                await JsonSerializer.SerializeAsync(stream, normalized, JsonOptions, cancellationToken);
                await stream.FlushAsync(cancellationToken);
            }
            File.Move(temporaryPath, _preferencesPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                try { File.Delete(temporaryPath); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            _gate.Release();
        }
    }

    private static UserPreferences Normalize(UserPreferences preferences)
    {
        var view = preferences.View is "Grid" or "List" or "Compact" ? preferences.View : "Grid";
        var sort = Enum.TryParse<GameHub.Core.Services.GameSort>(preferences.Sort, ignoreCase: true, out var parsedSort) &&
                   Enum.IsDefined(typeof(GameHub.Core.Services.GameSort), parsedSort)
            ? parsedSort.ToString()
            : "Title";
        var platform = preferences.PlatformId?.Trim().ToLowerInvariant();
        if (platform is not ("steam" or "epic" or "xbox" or "manual")) platform = null;
        var genre = string.IsNullOrWhiteSpace(preferences.Genre) ? null : preferences.Genre.Trim();
        var search = preferences.Search?.Trim() ?? string.Empty;
        var theme = preferences.Theme is "System" or "Dark" or "Light" ? preferences.Theme : "System";
        var favorites = preferences.FavoritesOnly;
        var installed = favorites ? false : preferences.InstalledOnly;

        return new UserPreferences(
            Version: 1,
            View: view,
            Sort: sort,
            PlatformId: platform,
            Genre: genre,
            Search: search,
            InstalledOnly: installed,
            FavoritesOnly: favorites,
            Theme: theme);
    }
}
