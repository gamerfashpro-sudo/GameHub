using GameHub.Core.Contracts;
using GameHub.Core.Services;
using GameHub.Infrastructure.Launching;
using GameHub.Infrastructure.Persistence;
using GameHub.Infrastructure.Tracking;
using GameHub.Infrastructure.Platforms.Steam;
using GameHub.Infrastructure.Platforms.Epic;
using GameHub.Infrastructure.Platforms.Xbox;
using GameHub.Infrastructure.News;
using GameHub.Infrastructure.Export;
using GameHub.Infrastructure.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Serilog;

namespace GameHub.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddGameHubInfrastructure(this IServiceCollection services, string dataDirectory)
    {
        Directory.CreateDirectory(dataDirectory);
        Directory.CreateDirectory(Path.Combine(dataDirectory, "logs"));
        var databasePath = Path.Combine(dataDirectory, "gamehub.db");

        services.AddDbContextFactory<GameHubDbContext>(options =>
            options.UseSqlite($"Data Source={databasePath};Cache=Shared;Foreign Keys=True"));
        services.AddSingleton<LibraryCsvExportService>();
        services.AddSingleton(new DiagnosticsExportService(
            Path.Combine(dataDirectory, "logs"), databasePath));
        services.AddSingleton<DatabaseBackupService>(provider => new DatabaseBackupService(
            databasePath,
            Path.Combine(dataDirectory, "backups"),
            provider.GetRequiredService<IDbContextFactory<GameHubDbContext>>()));
        services.AddSingleton(new UserPreferencesService(Path.Combine(dataDirectory, "preferences.json")));

        services.AddSingleton<IGameRepository, EfGameRepository>();
        services.AddSingleton<IPlaySessionRepository, EfPlaySessionRepository>();
        services.AddSingleton<IGameCollectionRepository, EfGameCollectionRepository>();
        services.AddSingleton<LibraryService>();
        services.AddSingleton<GameCollectionService>();
        services.AddSingleton<RecommendationService>();
        services.AddSingleton<IGameLauncher, ProcessGameLauncher>();
        services.AddSingleton<PlaySessionService>();
        var newsHttpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        newsHttpClient.DefaultRequestHeaders.UserAgent.ParseAdd("GameHub/0.1");
        services.AddSingleton(newsHttpClient);
        services.AddSingleton<INewsProvider, SteamNewsProvider>();
        services.AddSingleton<NewsService>();
        services.AddSingleton<IPlatformIntegration, SteamIntegration>();
        services.AddSingleton<IPlatformIntegration, EpicGamesIntegration>();
        services.AddSingleton<IPlatformIntegration, XboxPcIntegration>();

        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Information()
            .WriteTo.File(Path.Combine(dataDirectory, "logs", "gamehub-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 14,
                shared: true)
            .CreateLogger();

        return services;
    }
}
