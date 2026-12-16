using System.IO.Compression;
using GameHub.Infrastructure.Diagnostics;
using Xunit;

namespace GameHub.Tests;

public sealed class DiagnosticsExportServiceTests
{
    [Fact]
    public async Task ExportAsync_IncludesLogsAndRuntimeReportButNotDatabase()
    {
        var directory = Path.Combine(Path.GetTempPath(), "GameHub.Tests", Guid.NewGuid().ToString("N"));
        var logs = Path.Combine(directory, "logs");
        Directory.CreateDirectory(logs);
        var database = Path.Combine(directory, "gamehub.db");
        var archivePath = Path.Combine(directory, "diagnostics.zip");
        await File.WriteAllTextAsync(Path.Combine(logs, "gamehub-2026-12-14.log"), "sample log");
        await File.WriteAllTextAsync(database, "private database bytes");

        try
        {
            await new DiagnosticsExportService(logs, database).ExportAsync(archivePath);
            using var archive = ZipFile.OpenRead(archivePath);
            Assert.Contains(archive.Entries, entry => entry.FullName == "diagnostics.txt");
            Assert.Contains(archive.Entries, entry => entry.FullName == "logs/gamehub-2026-12-14.log");
            Assert.DoesNotContain(archive.Entries, entry => entry.FullName.Contains("gamehub.db", StringComparison.OrdinalIgnoreCase));
            var report = archive.GetEntry("diagnostics.txt")!;
            using var reader = new StreamReader(report.Open());
            var content = await reader.ReadToEndAsync();
            Assert.Contains("does not include the SQLite database", content);
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task ExportAsync_SkipsOversizedLogsAndKeepsArchiveBounded()
    {
        var directory = Path.Combine(Path.GetTempPath(), "GameHub.Tests", Guid.NewGuid().ToString("N"));
        var logs = Path.Combine(directory, "logs");
        Directory.CreateDirectory(logs);
        var archivePath = Path.Combine(directory, "diagnostics.zip");
        await File.WriteAllTextAsync(Path.Combine(logs, "gamehub-small.log"), "small log");
        await File.WriteAllBytesAsync(Path.Combine(logs, "gamehub-large.log"), new byte[5 * 1024 * 1024 + 1]);

        try
        {
            await new DiagnosticsExportService(logs, Path.Combine(directory, "gamehub.db")).ExportAsync(archivePath);
            using var archive = ZipFile.OpenRead(archivePath);
            Assert.Contains(archive.Entries, entry => entry.FullName == "logs/gamehub-small.log");
            Assert.DoesNotContain(archive.Entries, entry => entry.FullName == "logs/gamehub-large.log");
            using var reader = new StreamReader(archive.GetEntry("diagnostics.txt")!.Open());
            var report = await reader.ReadToEndAsync();
            Assert.Contains("Log export limits", report);
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }


    [Fact]
    public async Task ExportAsync_WhenCancelled_PreservesExistingArchiveAndRemovesTemporaryFile()
    {
        var directory = Path.Combine(Path.GetTempPath(), "GameHub.Tests", Guid.NewGuid().ToString("N"));
        var logs = Path.Combine(directory, "logs");
        Directory.CreateDirectory(logs);
        var archivePath = Path.Combine(directory, "diagnostics.zip");
        var originalBytes = System.Text.Encoding.UTF8.GetBytes("existing archive placeholder");
        await File.WriteAllBytesAsync(archivePath, originalBytes);
        await File.WriteAllTextAsync(Path.Combine(logs, "gamehub-test.log"), "sample log");
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        try
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                new DiagnosticsExportService(logs, Path.Combine(directory, "gamehub.db"))
                    .ExportAsync(archivePath, cancellation.Token));

            Assert.Equal(originalBytes, await File.ReadAllBytesAsync(archivePath));
            Assert.Empty(Directory.EnumerateFiles(directory, "diagnostics.zip.*.tmp", SearchOption.TopDirectoryOnly));
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }


    [Fact]
    public async Task ExportAsync_ConcurrentExportsToSameDestination_DoNotDeleteEachOthersTemporaryFiles()
    {
        var directory = Path.Combine(Path.GetTempPath(), "GameHub.Tests", Guid.NewGuid().ToString("N"));
        var logs = Path.Combine(directory, "logs");
        Directory.CreateDirectory(logs);
        var archivePath = Path.Combine(directory, "diagnostics.zip");
        await File.WriteAllTextAsync(Path.Combine(logs, "gamehub-test.log"), new string('x', 64 * 1024));
        var first = new DiagnosticsExportService(logs, Path.Combine(directory, "gamehub.db"));
        var second = new DiagnosticsExportService(logs, Path.Combine(directory, "gamehub.db"));

        try
        {
            await Task.WhenAll(first.ExportAsync(archivePath), second.ExportAsync(archivePath));
            using var archive = ZipFile.OpenRead(archivePath);
            Assert.Contains(archive.Entries, entry => entry.FullName == "diagnostics.txt");
            Assert.Contains(archive.Entries, entry => entry.FullName == "logs/gamehub-test.log");
            Assert.Empty(Directory.EnumerateFiles(directory, "diagnostics.zip.*.tmp", SearchOption.TopDirectoryOnly));
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task ExportAsync_RequiresZipExtension()
    {
        var service = new DiagnosticsExportService(Path.GetTempPath(), Path.Combine(Path.GetTempPath(), "gamehub.db"));
        await Assert.ThrowsAsync<ArgumentException>(() => service.ExportAsync(Path.Combine(Path.GetTempPath(), "diagnostics.txt")));
    }
}
