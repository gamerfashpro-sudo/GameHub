using GameHub.Infrastructure;
using GameHub.Infrastructure.Persistence;
using GameHub.Infrastructure.Tracking;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.UI.Xaml;

namespace GameHub.App;

public partial class App : Application
{
    private Window? _window;
    public static IServiceProvider Services { get; private set; } = null!;

    public App()
    {
        InitializeComponent();
        var dataDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "GameHub");

        var services = new ServiceCollection();
        services.AddGameHubInfrastructure(dataDirectory);
        Services = services.BuildServiceProvider();
    }

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        try
        {
            var factory = Services.GetRequiredService<IDbContextFactory<GameHubDbContext>>();
            await GameHubDatabaseInitializer.InitializeAsync(factory);
            await Services.GetRequiredService<PlaySessionService>().ResumeOpenSessionsAsync();

            _window = new MainWindow();
            _window.Activate();
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"GameHub startup failed: {ex}");
            throw;
        }
    }
}
