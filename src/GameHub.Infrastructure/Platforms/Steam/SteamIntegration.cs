using System.Runtime.CompilerServices;
using Microsoft.Win32;
using System.Text.RegularExpressions;
using GameHub.Core.Contracts;

namespace GameHub.Infrastructure.Platforms.Steam;

public sealed partial class SteamIntegration : IPlatformIntegration
{
    public string PlatformId => "steam";
    public string DisplayName => "Steam";

    public Task<PlatformDetection> DetectInstallationAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var candidates = new List<string>
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Steam")
        };
        if (OperatingSystem.IsWindows())
        {
            try
            {
                using var userKey = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
                var userPath = userKey?.GetValue("SteamPath") as string ?? userKey?.GetValue("InstallPath") as string;
                if (!string.IsNullOrWhiteSpace(userPath)) candidates.Insert(0, userPath.Replace('/', Path.DirectorySeparatorChar));

                using var machineKey = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\WOW6432Node\Valve\Steam");
                var machinePath = machineKey?.GetValue("InstallPath") as string;
                if (!string.IsNullOrWhiteSpace(machinePath)) candidates.Insert(0, machinePath);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException)
            {
                // Standard install locations remain available as a fallback.
            }
        }

        var root = candidates.FirstOrDefault(Directory.Exists);
        return Task.FromResult(new PlatformDetection(PlatformId, DisplayName, root is not null, root,
            root is null ? "Steam installation was not found in standard locations." : null));
    }

    public async IAsyncEnumerable<DiscoveredGame> ScanGamesAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var detection = await DetectInstallationAsync(cancellationToken);
        if (!detection.IsInstalled || detection.InstallPath is null) yield break;

        var libraryFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            detection.InstallPath
        };

        var libraryFile = Path.Combine(detection.InstallPath, "steamapps", "libraryfolders.vdf");
        if (File.Exists(libraryFile))
        {
            try
            {
                var content = await File.ReadAllTextAsync(libraryFile, cancellationToken);
                foreach (Match match in LibraryPathRegex().Matches(content))
                {
                    var path = match.Groups["path"].Value.Replace(@"\\", @"\");
                    if (Directory.Exists(path)) libraryFolders.Add(Path.GetFullPath(path));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }

        foreach (var library in libraryFolders)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var steamApps = Path.Combine(library, "steamapps");
            if (!Directory.Exists(steamApps)) continue;

            string[] manifests;
            try { manifests = Directory.EnumerateFiles(steamApps, "appmanifest_*.acf").ToArray(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; }

            foreach (var manifest in manifests)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string text;
                try { text = await File.ReadAllTextAsync(manifest, cancellationToken); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; }
                var appIdMatch = AppIdRegex().Match(Path.GetFileName(manifest));
                var name = NameRegex().Match(text).Groups["name"].Value.Trim();
                var installDir = InstallDirRegex().Match(text).Groups["dir"].Value.Trim();
                if (!appIdMatch.Success || string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(installDir)) continue;

                var fullInstall = ResolveInstallDirectory(steamApps, installDir);
                if (fullInstall is null) continue;
                yield return new DiscoveredGame(PlatformId, appIdMatch.Groups["id"].Value, name,
                    fullInstall, null, Directory.Exists(fullInstall));
            }
        }
    }

    public Task<string?> GetLaunchUriAsync(string platformGameId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!uint.TryParse(platformGameId, out _))
            throw new ArgumentException("Steam App ID must be numeric.", nameof(platformGameId));

        return Task.FromResult<string?>($"steam://run/{platformGameId}");
    }

    private static string? ResolveInstallDirectory(string steamApps, string installDirectoryName)
    {
        try
        {
            if (Path.IsPathRooted(installDirectoryName) ||
                installDirectoryName.Contains(Path.DirectorySeparatorChar) ||
                installDirectoryName.Contains(Path.AltDirectorySeparatorChar) ||
                installDirectoryName is "." or "..")
                return null;

            var commonRoot = Path.GetFullPath(Path.Combine(steamApps, "common"));
            var candidate = Path.GetFullPath(Path.Combine(commonRoot, installDirectoryName));
            var prefix = commonRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            return candidate.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? candidate : null;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException)
        {
            return null;
        }
    }

    [GeneratedRegex("\"path\"\\s*\"(?<path>[^\"]+)\"", RegexOptions.IgnoreCase)]
    private static partial Regex LibraryPathRegex();

    [GeneratedRegex(@"appmanifest_(?<id>\d+)\.acf", RegexOptions.IgnoreCase)]
    private static partial Regex AppIdRegex();

    [GeneratedRegex("\"name\"\\s*\"(?<name>[^\"]+)\"", RegexOptions.IgnoreCase)]
    private static partial Regex NameRegex();

    [GeneratedRegex("\"installdir\"\\s*\"(?<dir>[^\"]+)\"", RegexOptions.IgnoreCase)]
    private static partial Regex InstallDirRegex();
}
