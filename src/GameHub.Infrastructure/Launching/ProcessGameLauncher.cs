using System.ComponentModel;
using System.Diagnostics;
using GameHub.Core.Contracts;

namespace GameHub.Infrastructure.Launching;

public sealed class ProcessGameLauncher : IGameLauncher
{
    public Task<LaunchResult> LaunchAsync(LaunchRequest request, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(request.ExecutablePath))
            return Task.FromResult(new LaunchResult(false, null, "Executable path is missing."));

        try
        {
            var executable = Path.GetFullPath(request.ExecutablePath);
            if (!File.Exists(executable))
                return Task.FromResult(new LaunchResult(false, null, "The selected executable does not exist."));

            var workingDirectory = string.IsNullOrWhiteSpace(request.WorkingDirectory)
                ? Path.GetDirectoryName(executable)
                : Path.GetFullPath(request.WorkingDirectory);

            if (!string.IsNullOrWhiteSpace(workingDirectory) && !Directory.Exists(workingDirectory))
                return Task.FromResult(new LaunchResult(false, null, "The working directory does not exist."));

            var startInfo = new ProcessStartInfo
            {
                FileName = executable,
                WorkingDirectory = workingDirectory ?? Environment.CurrentDirectory,
                UseShellExecute = false
            };

            foreach (var argument in request.Arguments)
                startInfo.ArgumentList.Add(argument);

            using var process = Process.Start(startInfo);
            return Task.FromResult(process is null
                ? new LaunchResult(false, null, "Windows did not create the process.")
                : new LaunchResult(true, process.Id, null, TryGetStartTime(process)));
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or UnauthorizedAccessException or ArgumentException or IOException or NotSupportedException)
        {
            return Task.FromResult(new LaunchResult(false, null, ex.Message));
        }
    }


    public Task<LaunchResult> LaunchUriAsync(string uri, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!Uri.TryCreate(uri, UriKind.Absolute, out var target) || !IsSupportedPlatformUri(target))
            return Task.FromResult(new LaunchResult(false, null, "The platform launch URI is invalid or not supported."));

        try
        {
            using var process = Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
            // ShellExecute can successfully dispatch a protocol request without returning a process handle.
            return Task.FromResult(new LaunchResult(true, process?.Id, null));
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or UnauthorizedAccessException or ArgumentException or IOException or NotSupportedException)
        {
            return Task.FromResult(new LaunchResult(false, null, ex.Message));
        }
    }


    private static bool IsSupportedPlatformUri(Uri target)
    {
        if (target.Scheme.Equals("steam", StringComparison.OrdinalIgnoreCase))
        {
            return target.Host.Equals("run", StringComparison.OrdinalIgnoreCase) &&
                   uint.TryParse(target.AbsolutePath.Trim('/'), out _);
        }

        if (target.Scheme.Equals("com.epicgames.launcher", StringComparison.OrdinalIgnoreCase))
        {
            var appPath = target.AbsolutePath.Trim('/');
            return target.Host.Equals("apps", StringComparison.OrdinalIgnoreCase) &&
                   !string.IsNullOrWhiteSpace(appPath) &&
                   !appPath.Contains('/') &&
                   !appPath.Contains('\\');
        }

        return false;
    }

    private static DateTimeOffset? TryGetStartTime(Process process)
    {
        try { return new DateTimeOffset(process.StartTime.ToUniversalTime()); }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or UnauthorizedAccessException) { return null; }
    }
}
