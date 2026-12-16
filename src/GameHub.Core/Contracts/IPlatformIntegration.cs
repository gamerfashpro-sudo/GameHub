namespace GameHub.Core.Contracts;

public sealed record PlatformDetection(string PlatformId, string DisplayName, bool IsInstalled, string? InstallPath, string? Diagnostic);
public sealed record DiscoveredGame(
    string PlatformId,
    string PlatformGameId,
    string Title,
    string? InstallDirectory,
    string? ExecutablePath,
    bool IsInstalled);

public interface IPlatformIntegration
{
    string PlatformId { get; }
    string DisplayName { get; }
    Task<PlatformDetection> DetectInstallationAsync(CancellationToken cancellationToken = default);
    IAsyncEnumerable<DiscoveredGame> ScanGamesAsync(CancellationToken cancellationToken = default);
    Task<string?> GetLaunchUriAsync(string platformGameId, CancellationToken cancellationToken = default);
}
