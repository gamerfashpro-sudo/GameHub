namespace GameHub.Core.Domain;

public sealed class PlaySession
{
    private PlaySession() { }

    public PlaySession(Guid gameId, DateTimeOffset startedAtUtc, int? processId, DateTimeOffset? processStartedAtUtc)
    {
        if (gameId == Guid.Empty) throw new ArgumentException("Game id is required.", nameof(gameId));
        if (processId is <= 0) throw new ArgumentOutOfRangeException(nameof(processId));
        Id = Guid.NewGuid();
        GameId = gameId;
        StartedAtUtc = startedAtUtc;
        ProcessId = processId;
        ProcessStartedAtUtc = processStartedAtUtc;
    }

    public static PlaySession CreateManualCorrection(Guid gameId, DateTimeOffset startedAtUtc, long durationSeconds)
    {
        if (durationSeconds <= 0) throw new ArgumentOutOfRangeException(nameof(durationSeconds), "A manual session must have a positive duration.");
        var session = new PlaySession(gameId, startedAtUtc, null, null);
        session.Complete(startedAtUtc.AddSeconds(durationSeconds));
        session.CorrectDuration(durationSeconds);
        return session;
    }

    public Guid Id { get; private set; }
    public Guid GameId { get; private set; }
    public DateTimeOffset StartedAtUtc { get; private set; }
    public int? ProcessId { get; private set; }
    public DateTimeOffset? ProcessStartedAtUtc { get; private set; }
    public DateTimeOffset? EndedAtUtc { get; private set; }
    public long DurationSeconds { get; private set; }
    public bool IsManualCorrection { get; private set; }
    public bool WasInterrupted { get; private set; }

    public void Complete(DateTimeOffset endedAtUtc)
    {
        if (EndedAtUtc is not null) throw new InvalidOperationException("Session is already completed.");
        if (endedAtUtc < StartedAtUtc) throw new ArgumentOutOfRangeException(nameof(endedAtUtc));
        EndedAtUtc = endedAtUtc;
        DurationSeconds = (long)(endedAtUtc - StartedAtUtc).TotalSeconds;
    }

    public void CompleteTracked(DateTimeOffset endedAtUtc, long trackedDurationSeconds)
    {
        if (EndedAtUtc is not null) throw new InvalidOperationException("Session is already completed.");
        if (endedAtUtc < StartedAtUtc) throw new ArgumentOutOfRangeException(nameof(endedAtUtc));
        if (trackedDurationSeconds < 0) throw new ArgumentOutOfRangeException(nameof(trackedDurationSeconds));
        var wallClockSeconds = (long)(endedAtUtc - StartedAtUtc).TotalSeconds;
        if (trackedDurationSeconds > wallClockSeconds + 1)
            throw new ArgumentOutOfRangeException(nameof(trackedDurationSeconds), "Tracked time cannot exceed the session's elapsed time.");

        EndedAtUtc = endedAtUtc;
        DurationSeconds = Math.Min(trackedDurationSeconds, wallClockSeconds);
    }

    public void MarkInterrupted()
    {
        if (EndedAtUtc is not null) return;
        EndedAtUtc = StartedAtUtc;
        DurationSeconds = 0;
        WasInterrupted = true;
    }

    public void CorrectDuration(long seconds)
    {
        if (seconds < 0) throw new ArgumentOutOfRangeException(nameof(seconds));
        DurationSeconds = seconds;
        IsManualCorrection = true;
    }
}
