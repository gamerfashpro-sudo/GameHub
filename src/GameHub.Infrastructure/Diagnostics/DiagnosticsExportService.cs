using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace GameHub.Infrastructure.Diagnostics;

/// <summary>Creates a user-initiated diagnostics archive without including the game database or assets.</summary>
public sealed class DiagnosticsExportService(string logDirectory, string databasePath)
{
    private const int MaximumLogFiles = 14;
    private const long MaximumSingleLogBytes = 5 * 1024 * 1024;
    private const long MaximumTotalLogBytes = 20 * 1024 * 1024;
    private readonly string _logDirectory = Path.GetFullPath(logDirectory);
    private readonly string _databasePath = Path.GetFullPath(databasePath);

    public async Task ExportAsync(string destinationPath, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(destinationPath))
            throw new ArgumentException("A destination path is required.", nameof(destinationPath));

        var fullPath = Path.GetFullPath(destinationPath);
        if (!string.Equals(Path.GetExtension(fullPath), ".zip", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("The diagnostics archive must use the .zip extension.", nameof(destinationPath));

        var directory = Path.GetDirectoryName(fullPath)
            ?? throw new InvalidOperationException("The destination directory could not be resolved.");
        Directory.CreateDirectory(directory);
        var temporaryPath = fullPath + "." + Guid.NewGuid().ToString("N") + ".tmp";

        try
        {
            await using (var file = new FileStream(temporaryPath, FileMode.Create, FileAccess.ReadWrite, FileShare.None, 16_384, useAsync: true))
            using (var archive = new ZipArchive(file, ZipArchiveMode.Create, leaveOpen: true, Encoding.UTF8))
            {
                var logFiles = SelectLogFiles();
                long includedLogBytes = 0;
                var includedLogFiles = 0;

                foreach (var logPath in logFiles)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var entry = archive.CreateEntry($"logs/{Path.GetFileName(logPath)}", CompressionLevel.Optimal);
                    await using var source = new FileStream(logPath, FileMode.Open, FileAccess.Read,
                        FileShare.ReadWrite | FileShare.Delete, 16_384, useAsync: true);
                    await using var target = entry.Open();
                    var remaining = MaximumTotalLogBytes - includedLogBytes;
                    var copied = await CopyBoundedAsync(source, target, remaining, cancellationToken).ConfigureAwait(false);
                    includedLogBytes += copied;
                    includedLogFiles++;
                }

                var databaseExists = File.Exists(_databasePath);
                var databaseSize = databaseExists ? new FileInfo(_databasePath).Length : 0;
                var version = Assembly.GetEntryAssembly()?.GetName().Version?.ToString() ?? "unknown";
                var report = new StringBuilder()
                    .AppendLine("GameHub diagnostics")
                    .AppendLine($"Application version: {version}")
                    .AppendLine($"Created UTC: {DateTimeOffset.UtcNow:O}")
                    .AppendLine($"OS: {RuntimeInformation.OSDescription}")
                    .AppendLine($"OS architecture: {RuntimeInformation.OSArchitecture}")
                    .AppendLine($"Process architecture: {RuntimeInformation.ProcessArchitecture}")
                    .AppendLine($".NET runtime: {RuntimeInformation.FrameworkDescription}")
                    .AppendLine($"Database present: {databaseExists}")
                    .AppendLine($"Database size bytes: {databaseSize}")
                    .AppendLine($"Included log files: {includedLogFiles}")
                    .AppendLine($"Included log bytes: {includedLogBytes}")
                    .AppendLine($"Log export limits: {MaximumLogFiles} files, {MaximumSingleLogBytes} bytes per file, {MaximumTotalLogBytes} bytes total")
                    .AppendLine()
                    .AppendLine("Privacy note: this archive contains application logs and basic runtime metadata only.")
                    .AppendLine("It does not include the SQLite database, game library, cover images, or backups.")
                    .AppendLine("Review logs before sharing; exception details may contain local file paths.")
                    .ToString();

                var reportEntry = archive.CreateEntry("diagnostics.txt", CompressionLevel.Optimal);
                await using var reportStream = reportEntry.Open();
                await using var writer = new StreamWriter(reportStream, new UTF8Encoding(false));
                await writer.WriteAsync(report.AsMemory(), cancellationToken).ConfigureAwait(false);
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

    private string[] SelectLogFiles()
    {
        if (!Directory.Exists(_logDirectory)) return Array.Empty<string>();

        var selected = new List<string>(MaximumLogFiles);
        long totalBytes = 0;
        foreach (var path in Directory.EnumerateFiles(_logDirectory, "gamehub-*.log", SearchOption.TopDirectoryOnly)
                     .OrderByDescending(File.GetLastWriteTimeUtc))
        {
            if (selected.Count >= MaximumLogFiles) break;
            try
            {
                var attributes = File.GetAttributes(path);
                if ((attributes & FileAttributes.ReparsePoint) != 0) continue;
                var length = new FileInfo(path).Length;
                if (length < 0 || length > MaximumSingleLogBytes || totalBytes + length > MaximumTotalLogBytes) continue;
                selected.Add(path);
                totalBytes += length;
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
            catch (UnauthorizedAccessException) { }
            catch (IOException) { }
        }
        return selected.ToArray();
    }

    private static async Task<long> CopyBoundedAsync(Stream source, Stream destination, long maximumBytes, CancellationToken cancellationToken)
    {
        var buffer = new byte[16_384];
        long total = 0;
        while (total < maximumBytes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var requested = (int)Math.Min(buffer.Length, maximumBytes - total);
            var read = await source.ReadAsync(buffer.AsMemory(0, requested), cancellationToken).ConfigureAwait(false);
            if (read == 0) break;
            await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
            total += read;
        }
        return total;
    }
}
