using GameHub.Core.Contracts;
using GameHub.Infrastructure.Launching;
using Xunit;

namespace GameHub.Tests;

public sealed class ProcessGameLauncherTests
{
    private readonly ProcessGameLauncher _launcher = new();

    [Fact]
    public async Task LaunchAsync_RejectsMissingExecutable()
    {
        var result = await _launcher.LaunchAsync(new LaunchRequest(
            Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"), "missing.exe"),
            null,
            Array.Empty<string>()));

        Assert.False(result.Started);
        Assert.Null(result.ProcessId);
        Assert.NotNull(result.Error);
        Assert.Contains("does not exist", result.Error!, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("https://example.com")]
    [InlineData("file:///C:/Windows/win.ini")]
    [InlineData("javascript:alert(1)")]
    [InlineData("not a uri")]
    public async Task LaunchUriAsync_RejectsUnsupportedOrMalformedSchemes(string uri)
    {
        var result = await _launcher.LaunchUriAsync(uri);

        Assert.False(result.Started);
        Assert.Null(result.ProcessId);
        Assert.NotNull(result.Error);
    }

    [Theory]
    [InlineData("steam://run/not-a-number")]
    [InlineData("steam://open/123")]
    [InlineData("com.epicgames.launcher://apps/")]
    [InlineData("com.epicgames.launcher://other/app-id")]
    public async Task LaunchUriAsync_RejectsMalformedPlatformRoutes(string uri)
    {
        var result = await _launcher.LaunchUriAsync(uri);

        Assert.False(result.Started);
        Assert.Null(result.ProcessId);
    }

    [Fact]
    public async Task LaunchUriAsync_ObservesCancellationBeforeDispatch()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => _launcher.LaunchUriAsync("steam://run/123", cancellation.Token));
    }
}
