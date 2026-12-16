using System.Globalization;
using System.Text;
using GameHub.Core.Contracts;

namespace GameHub.Infrastructure.Export;

/// <summary>Exports user-owned library metadata without modifying the database.</summary>
public sealed class LibraryCsvExportService(IGameRepository games)
{
    private static readonly string[] Header =
    [
        "Title", "Platform", "Platform game ID", "Installed", "Favorite", "Genre",
        "Developer", "Publisher", "User rating", "Playtime seconds", "Last played UTC",
        "Added UTC", "Install directory", "Executable path", "Description"
    ];

    public async Task ExportAsync(string destinationPath, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(destinationPath))
            throw new ArgumentException("A destination path is required.", nameof(destinationPath));

        var fullPath = Path.GetFullPath(destinationPath);
        if (!string.Equals(Path.GetExtension(fullPath), ".csv", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("The export destination must use the .csv extension.", nameof(destinationPath));

        var directory = Path.GetDirectoryName(fullPath)
            ?? throw new InvalidOperationException("The destination directory could not be resolved.");
        Directory.CreateDirectory(directory);
        var temporaryPath = fullPath + ".tmp";

        try
        {
            var allGames = await games.GetAllAsync(cancellationToken);
            await using (var stream = new FileStream(temporaryPath, FileMode.Create, FileAccess.Write, FileShare.None, 16_384, useAsync: true))
            await using (var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true)))
            {
                await writer.WriteLineAsync(string.Join(",", Header.Select(EscapeCsv))).ConfigureAwait(false);
                foreach (var game in allGames.OrderBy(item => item.Title, StringComparer.CurrentCultureIgnoreCase))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var fields = new string?[]
                    {
                        game.Title,
                        game.PlatformId,
                        game.PlatformGameId,
                        game.IsInstalled ? "true" : "false",
                        game.IsFavorite ? "true" : "false",
                        game.Genre,
                        game.Developer,
                        game.Publisher,
                        game.UserRating?.ToString(CultureInfo.InvariantCulture),
                        game.TotalPlaytimeSeconds.ToString(CultureInfo.InvariantCulture),
                        game.LastPlayedAtUtc?.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
                        game.AddedAtUtc.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
                        game.InstallDirectory,
                        game.ExecutablePath,
                        game.Description
                    };
                    await writer.WriteLineAsync(string.Join(",", fields.Select(EscapeCsv))).ConfigureAwait(false);
                }
                await writer.FlushAsync(cancellationToken).ConfigureAwait(false);
            }

            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporaryPath, fullPath, overwrite: true);
        }
        finally
        {
            try { if (File.Exists(temporaryPath)) File.Delete(temporaryPath); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    private static string EscapeCsv(string? value)
    {
        var safe = value ?? string.Empty;
        var firstMeaningfulCharacter = safe.TrimStart();
        var startsWithFormula = firstMeaningfulCharacter.Length > 0 &&
                                (firstMeaningfulCharacter[0] == '=' || firstMeaningfulCharacter[0] == '+' ||
                                 firstMeaningfulCharacter[0] == '-' || firstMeaningfulCharacter[0] == '@');
        var startsWithControlCharacter = safe.Length > 0 && char.IsControl(safe[0]);
        if (startsWithFormula || startsWithControlCharacter)
            safe = "'" + safe;
        return '"' + safe.Replace("\"", "\"\"", StringComparison.Ordinal) + '"';
    }
}
