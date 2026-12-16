using System.Runtime.CompilerServices;
using System.Text.Json;
using GameHub.Core.Contracts;

namespace GameHub.Infrastructure.Platforms.Epic;

public sealed class EpicGamesIntegration : IPlatformIntegration
{
    private static readonly string ManifestDirectory = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "Epic", "EpicGamesLauncher", "Data", "Manifests");

    private static readonly string[] LauncherCandidates =
    [
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Epic Games", "Launcher", "Portal", "Binaries", "Win64", "EpicGamesLauncher.exe"),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Epic Games", "Launcher", "Portal", "Binaries", "Win64", "EpicGamesLauncher.exe")
    ];

    public string PlatformId => "epic";
    public string DisplayName => "Epic Games";

    public Task<PlatformDetection> DetectInstallationAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var launcher = LauncherCandidates.FirstOrDefault(File.Exists);
        var manifestsExist = Directory.Exists(ManifestDirectory);
        var installed = launcher is not null || manifestsExist;
        return Task.FromResult(new PlatformDetection(
            PlatformId,
            DisplayName,
            installed,
            launcher is null ? (manifestsExist ? ManifestDirectory : null) : Path.GetDirectoryName(launcher),
            installed ? null : "Epic Games Launcher was not found in standard locations."));
    }

    public async IAsyncEnumerable<DiscoveredGame> ScanGamesAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        if (!Directory.Exists(ManifestDirectory)) yield break;
        string[] manifests;
        try { manifests = Directory.EnumerateFiles(ManifestDirectory, "*.item", SearchOption.TopDirectoryOnly).ToArray(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { manifests = Array.Empty<string>(); }

        foreach (var manifestPath in manifests)
        {
            cancellationToken.ThrowIfCancellationRequested();
            EpicManifest? manifest;
            try
            {
                await using var stream = File.OpenRead(manifestPath);
                using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
                manifest = EpicManifest.FromJson(document.RootElement);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                continue;
            }

            if (manifest is null || string.IsNullOrWhiteSpace(manifest.AppName))
                continue;
            var title = string.IsNullOrWhiteSpace(manifest.DisplayName) ? manifest.AppName : manifest.DisplayName;

            var installDirectory = NormalizeDirectory(manifest.InstallLocation);
            var installed = !manifest.IsIncomplete && installDirectory is not null && Directory.Exists(installDirectory);
            var executable = installed ? ResolveExecutable(installDirectory!, manifest.LaunchExecutable) : null;

            yield return new DiscoveredGame(
                PlatformId,
                manifest.AppName,
                title,
                installDirectory,
                executable,
                installed);
        }
    }

    public Task<string?> GetLaunchUriAsync(string platformGameId, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(platformGameId))
            throw new ArgumentException("Epic App Name is required.", nameof(platformGameId));
        return Task.FromResult<string?>($"com.epicgames.launcher://apps/{Uri.EscapeDataString(platformGameId)}?action=launch&silent=true");
    }

    private static string? NormalizeDirectory(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        try { return Path.GetFullPath(path.Trim()); }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException) { return null; }
    }

    private static string? ResolveExecutable(string installDirectory, string? launchExecutable)
    {
        if (string.IsNullOrWhiteSpace(launchExecutable)) return null;
        try
        {
            var root = Path.GetFullPath(installDirectory);
            var candidate = Path.GetFullPath(Path.IsPathRooted(launchExecutable)
                ? launchExecutable
                : Path.Combine(root, launchExecutable));
            var rootPrefix = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!candidate.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase)) return null;
            return File.Exists(candidate) ? candidate : null;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or NotSupportedException)
        {
            return null;
        }
    }

    private sealed record EpicManifest(string? AppName, string? DisplayName, string? InstallLocation, string? LaunchExecutable, bool IsIncomplete)
    {
        public static EpicManifest? FromJson(JsonElement root)
        {
            if (root.ValueKind != JsonValueKind.Object) return null;
            return new EpicManifest(
                ReadString(root, "AppName"),
                ReadString(root, "DisplayName"),
                ReadString(root, "InstallLocation"),
                ReadString(root, "LaunchExecutable"),
                ReadBoolean(root, "bIsIncompleteInstall"));
        }

        private static string? ReadString(JsonElement element, string propertyName)
        {
            foreach (var property in element.EnumerateObject())
                if (property.Name.Equals(propertyName, StringComparison.OrdinalIgnoreCase) && property.Value.ValueKind == JsonValueKind.String)
                    return property.Value.GetString();
            return null;
        }

        private static bool ReadBoolean(JsonElement element, string propertyName)
        {
            foreach (var property in element.EnumerateObject())
                if (property.Name.Equals(propertyName, StringComparison.OrdinalIgnoreCase))
                {
                    if (property.Value.ValueKind is JsonValueKind.True or JsonValueKind.False)
                        return property.Value.GetBoolean();
                    if (property.Value.ValueKind == JsonValueKind.String && bool.TryParse(property.Value.GetString(), out var parsed))
                        return parsed;
                }
            return false;
        }
    }
}
