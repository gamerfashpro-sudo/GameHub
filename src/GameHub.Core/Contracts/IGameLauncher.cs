namespace GameHub.Core.Contracts;

public sealed record LaunchRequest(string ExecutablePath, string? WorkingDirectory, IReadOnlyList<string> Arguments);
public sealed record LaunchResult(bool Started, int? ProcessId, string? Error, DateTimeOffset? ProcessStartedAtUtc = null);

public interface IGameLauncher
{
    Task<LaunchResult> LaunchAsync(LaunchRequest request, CancellationToken cancellationToken = default);
    Task<LaunchResult> LaunchUriAsync(string uri, CancellationToken cancellationToken = default);
}
