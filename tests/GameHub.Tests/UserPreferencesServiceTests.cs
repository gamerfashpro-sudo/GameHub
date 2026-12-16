using GameHub.Infrastructure.Persistence;
using Xunit;

namespace GameHub.Tests;

public sealed class UserPreferencesServiceTests
{
    [Fact]
    public async Task SaveAndLoad_PreservesLibraryPreferencesAndNormalizesPlatform()
    {
        var directory = Path.Combine(Path.GetTempPath(), "GameHub.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var service = new UserPreferencesService(Path.Combine(directory, "preferences.json"));
            await service.SaveAsync(new UserPreferences(
                View: "List",
                Sort: "Playtime",
                PlatformId: "STEAM",
                Genre: "RPG",
                Search: "  Starfield  ",
                InstalledOnly: true,
                Theme: "Light"));

            var loaded = await service.LoadAsync();
            Assert.Equal("List", loaded.View);
            Assert.Equal("Playtime", loaded.Sort);
            Assert.Equal("steam", loaded.PlatformId);
            Assert.Equal("RPG", loaded.Genre);
            Assert.Equal("Starfield", loaded.Search);
            Assert.True(loaded.InstalledOnly);
            Assert.False(loaded.FavoritesOnly);
            Assert.Equal("Light", loaded.Theme);
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }


    [Fact]
    public async Task Save_InvalidThemeFallsBackToSystem()
    {
        var directory = Path.Combine(Path.GetTempPath(), "GameHub.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, "preferences.json");
            var service = new UserPreferencesService(path);
            await service.SaveAsync(new UserPreferences(Theme: "Neon"));
            var loaded = await service.LoadAsync();
            Assert.Equal("System", loaded.Theme);
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Load_InvalidJsonReturnsSafeDefaults()
    {
        var directory = Path.Combine(Path.GetTempPath(), "GameHub.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, "preferences.json");
            await File.WriteAllTextAsync(path, "{ this is not valid json");
            var loaded = await new UserPreferencesService(path).LoadAsync();
            Assert.Equal("Grid", loaded.View);
            Assert.Equal("Title", loaded.Sort);
            Assert.Null(loaded.PlatformId);
            Assert.Equal("System", loaded.Theme);
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }
}
