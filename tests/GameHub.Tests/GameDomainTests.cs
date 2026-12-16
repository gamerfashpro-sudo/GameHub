using GameHub.Core.Domain;
using Xunit;

namespace GameHub.Tests;

public sealed class GameDomainTests
{
    [Fact]
    public void Game_RejectsBlankTitle()
    {
        Assert.Throws<ArgumentException>(() => new Game(" "));
    }

    [Fact]
    public void Game_AccumulatesPlaytimeAndKeepsLatestTimestamp()
    {
        var game = new Game("Test");
        var first = DateTimeOffset.UtcNow;
        game.RecordPlaytime(120, first);
        game.RecordPlaytime(60, first.AddMinutes(-1));

        Assert.Equal(180, game.TotalPlaytimeSeconds);
        Assert.Equal(first, game.LastPlayedAtUtc);
    }

    [Fact]
    public void PlaySession_RecordsProcessAndCanBeMarkedInterruptedWithoutInventingTime()
    {
        var started = DateTimeOffset.UtcNow;
        var session = new PlaySession(Guid.NewGuid(), started, 1234, started);

        session.MarkInterrupted();

        Assert.True(session.WasInterrupted);
        Assert.Equal(0, session.DurationSeconds);
        Assert.Equal(started, session.EndedAtUtc);
    }



    [Fact]
    public void PlaytimeCounter_ExcludesIdleSamplesAndCapsLongSamplingGaps()
    {
        var counter = new PlaytimeCounter(TimeSpan.FromSeconds(10));

        counter.AddSample(TimeSpan.FromSeconds(5), userIsIdle: false);
        counter.AddSample(TimeSpan.FromMinutes(20), userIsIdle: true);
        counter.AddSample(TimeSpan.FromSeconds(40), userIsIdle: false);

        Assert.Equal(15, counter.TotalSeconds);
    }

    [Fact]
    public void PlaytimeCounter_RejectsNegativeElapsedTime()
    {
        var counter = new PlaytimeCounter(TimeSpan.FromSeconds(10));
        Assert.Throws<ArgumentOutOfRangeException>(() => counter.AddSample(TimeSpan.FromSeconds(-1), userIsIdle: false));
    }

    [Fact]
    public void PlaySession_TrackedCompletionCanExcludeIdleTime()
    {
        var started = DateTimeOffset.UtcNow.AddMinutes(-20);
        var ended = started.AddMinutes(20);
        var session = new PlaySession(Guid.NewGuid(), started, 1234, started);

        session.CompleteTracked(ended, 420);

        Assert.Equal(420, session.DurationSeconds);
        Assert.Equal(ended, session.EndedAtUtc);
        Assert.False(session.WasInterrupted);
        Assert.False(session.IsManualCorrection);
    }

    [Fact]
    public void PlaySession_TrackedDurationCannotExceedElapsedTime()
    {
        var started = DateTimeOffset.UtcNow.AddMinutes(-1);
        var session = new PlaySession(Guid.NewGuid(), started, 1234, started);

        Assert.Throws<ArgumentOutOfRangeException>(() => session.CompleteTracked(started.AddSeconds(30), 32));
    }

    [Fact]
    public void PlaySession_TrackedDurationCannotBeNegative()
    {
        var started = DateTimeOffset.UtcNow;
        var session = new PlaySession(Guid.NewGuid(), started, 1234, started);

        Assert.Throws<ArgumentOutOfRangeException>(() => session.CompleteTracked(started.AddMinutes(1), -1));
    }

    [Fact]
    public void CoverPath_IsNormalizedAndCanBeCleared()
    {
        var game = new Game("Test");
        var coverPath = Path.Combine(Path.GetTempPath(), "game-cover.png");

        game.SetCover(coverPath);
        Assert.Equal(Path.GetFullPath(coverPath), game.CoverPath);

        game.SetCover(null);
        Assert.Null(game.CoverPath);
    }


    [Fact]
    public void ManualPlaySession_IsCompletedAndMarkedAsCorrection()
    {
        var started = DateTimeOffset.UtcNow.AddHours(-2);
        var session = PlaySession.CreateManualCorrection(Guid.NewGuid(), started, 5_400);

        Assert.Null(session.ProcessId);
        Assert.Equal(started.AddMinutes(90), session.EndedAtUtc);
        Assert.Equal(5_400, session.DurationSeconds);
        Assert.True(session.IsManualCorrection);
    }

    [Fact]
    public void ManualPlaySession_RejectsZeroOrNegativeDuration()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => PlaySession.CreateManualCorrection(Guid.NewGuid(), DateTimeOffset.UtcNow, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => PlaySession.CreateManualCorrection(Guid.NewGuid(), DateTimeOffset.UtcNow, -1));
    }

    [Fact]
    public void Game_CanClearUserRating()
    {
        var game = new Game("Test");
        game.SetUserRating(8);
        game.SetUserRating(null);

        Assert.Null(game.UserRating);
    }

    [Fact]
    public void Game_RenameTrimsWhitespace()
    {
        var game = new Game("Original");
        game.Rename("  Updated title  ");

        Assert.Equal("Updated title", game.Title);
    }

    [Fact]
    public void Rating_MustBeBetweenZeroAndTen()
    {
        var game = new Game("Test");
        Assert.Throws<ArgumentOutOfRangeException>(() => game.SetUserRating(11));
    }
}
