using System.Runtime.CompilerServices;
using System.Xml.Linq;
using GameHub.Core.Contracts;

namespace GameHub.Infrastructure.Platforms.Xbox;

public sealed class XboxPcIntegration : IPlatformIntegration
{
    public string PlatformId => "xbox";
    public string DisplayName => "Xbox PC";

    public Task<PlatformDetection> DetectInstallationAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var roots = GetXboxInstallRoots().Where(Directory.Exists).ToArray();
        var installed = roots.Length > 0;
        return Task.FromResult(new PlatformDetection(
            PlatformId,
            DisplayName,
            installed,
            roots.FirstOrDefault(),
            installed ? null : "No accessible XboxGames installation folder was found on fixed drives."));
    }

    public async IAsyncEnumerable<DiscoveredGame> ScanGamesAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        foreach (var root in GetXboxInstallRoots())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!Directory.Exists(root)) continue;

            IEnumerable<string> gameDirectories;
            try { gameDirectories = Directory.EnumerateDirectories(root).ToArray(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { continue; }

            foreach (var gameDirectory in gameDirectories)
            {
                cancellationToken.ThrowIfCancellationRequested();
                foreach (var configPath in FindConfigFiles(gameDirectory))
                {
                    var game = await ReadGameAsync(configPath, gameDirectory, cancellationToken);
                    if (game is not null) yield return game;
                }
            }
        }
    }

    public Task<string?> GetLaunchUriAsync(string platformGameId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        // Xbox PC installs do not expose one reliable public URI format for every game.
        // The adapter returns null and relies on a discovered executable when available.
        return Task.FromResult<string?>(null);
    }

    private static IEnumerable<string> GetXboxInstallRoots()
    {
        DriveInfo[] drives;
        try { drives = DriveInfo.GetDrives(); }
        catch { return Array.Empty<string>(); }

        var roots = new List<string>();
        foreach (var drive in drives)
        {
            if (drive.DriveType != DriveType.Fixed) continue;
            try
            {
                if (drive.IsReady) roots.Add(Path.Combine(drive.RootDirectory.FullName, "XboxGames"));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return roots.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static IEnumerable<string> FindConfigFiles(string gameDirectory)
    {
        var candidates = new[]
        {
            Path.Combine(gameDirectory, "MicrosoftGame.config"),
            Path.Combine(gameDirectory, "Content", "MicrosoftGame.config")
        };
        return candidates.Where(File.Exists);
    }

    private static async Task<DiscoveredGame?> ReadGameAsync(
        string configPath,
        string gameDirectory,
        CancellationToken cancellationToken)
    {
        try
        {
            await using var stream = File.OpenRead(configPath);
            var document = await XDocument.LoadAsync(stream, LoadOptions.None, cancellationToken);
            var identity = document.Descendants().FirstOrDefault(element => element.Name.LocalName == "Identity");
            var properties = document.Descendants().FirstOrDefault(element => element.Name.LocalName == "Properties");
            var executable = document.Descendants().FirstOrDefault(element => element.Name.LocalName == "Executable");

            var gameId = (string?)identity?.Attribute("Name");
            var title = properties?.Elements().FirstOrDefault(element => element.Name.LocalName == "DisplayName")?.Value;
            if (string.IsNullOrWhiteSpace(title)) title = Path.GetFileName(gameDirectory);
            if (!string.IsNullOrWhiteSpace(title) && title.Contains('.') && title.Length < 64 && title.Split('.')[0].All(character => char.IsUpper(character) || char.IsDigit(character)))
                title = null;
            if (string.IsNullOrWhiteSpace(gameId)) gameId = Path.GetFileName(gameDirectory);
            if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(gameId)) return null;

            var configDirectory = Path.GetDirectoryName(configPath)!;
            var executableName = (string?)executable?.Attribute("Name");
            var executablePath = ResolveExecutable(configDirectory, executableName);
            var installDirectory = Directory.Exists(Path.Combine(gameDirectory, "Content"))
                ? gameDirectory
                : configDirectory;

            return new DiscoveredGame(
                "xbox",
                gameId,
                title.Trim(),
                installDirectory,
                executablePath,
                true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Xml.XmlException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    private static string? ResolveExecutable(string configDirectory, string? executableName)
    {
        if (string.IsNullOrWhiteSpace(executableName)) return null;
        try
        {
            var root = Path.GetFullPath(configDirectory);
            var candidate = Path.GetFullPath(Path.IsPathRooted(executableName)
                ? executableName
                : Path.Combine(root, executableName));
            var prefix = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            return candidate.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) && File.Exists(candidate)
                ? candidate
                : null;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException)
        {
            return null;
        }
    }
}
