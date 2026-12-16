using System.Text;
using GameHub.Core.Contracts;
using GameHub.Core.Domain;
using GameHub.Infrastructure.Export;
using Xunit;

namespace GameHub.Tests;

public sealed class LibraryCsvExportServiceTests
{
    [Fact]
    public async Task ExportAsync_WritesQuotedUtf8CsvAndNeutralizesFormulaLikeText()
    {
        var directory = Path.Combine(Path.GetTempPath(), "GameHub.Tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "library.csv");
        var game = new Game("  =HYPERLINK(\"https://example.invalid\")");
        game.SetMetadata("Line one, line two\nthird line", "+Publisher", null, "Action", null);
        game.SetUserRating(9);
        game.RecordPlaytime(3600, DateTimeOffset.UtcNow);

        try
        {
            var exporter = new LibraryCsvExportService(new InMemoryGameRepository([game]));
            await exporter.ExportAsync(path);

            var bytes = await File.ReadAllBytesAsync(path);
            Assert.True(bytes.Take(3).SequenceEqual(new byte[] { 0xEF, 0xBB, 0xBF }));
            var csv = Encoding.UTF8.GetString(bytes);
            // Game.Rename trims title whitespace, so assert the normalized formula is still neutralized.
            Assert.Contains("\"'=HYPERLINK", csv);
            Assert.Contains("\"'+Publisher\"", csv);
            Assert.Contains("\"Line one, line two\nthird line\"", csv);
            Assert.Contains("\"3600\"", csv);
            Assert.False(File.Exists(path + ".tmp"));
        }
        finally
        {
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task ExportAsync_RequiresCsvExtension()
    {
        var exporter = new LibraryCsvExportService(new InMemoryGameRepository([]));
        await Assert.ThrowsAsync<ArgumentException>(() => exporter.ExportAsync(Path.Combine(Path.GetTempPath(), "library.txt")));
    }

    private sealed class InMemoryGameRepository(IReadOnlyList<Game> items) : IGameRepository
    {
        public Task<IReadOnlyList<Game>> GetAllAsync(CancellationToken cancellationToken = default) => Task.FromResult(items);
        public Task<Game?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) => Task.FromResult(items.FirstOrDefault(game => game.Id == id));
        public Task AddAsync(Game game, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task UpdateAsync(Game game, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task RemoveAsync(Guid id, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
