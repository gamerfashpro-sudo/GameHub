namespace GameHub.Core.Domain;

/// <summary>Accumulates verified active samples while excluding idle and oversized gaps.</summary>
public sealed class PlaytimeCounter
{
    private readonly TimeSpan _maximumSampleDuration;
    private TimeSpan _activeDuration;

    public PlaytimeCounter(TimeSpan maximumSampleDuration)
    {
        if (maximumSampleDuration <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(maximumSampleDuration));
        _maximumSampleDuration = maximumSampleDuration;
    }

    public TimeSpan ActiveDuration => _activeDuration;
    public long TotalSeconds => Math.Max(0, (long)Math.Round(_activeDuration.TotalSeconds, MidpointRounding.AwayFromZero));

    public void AddSample(TimeSpan elapsed, bool userIsIdle)
    {
        if (elapsed < TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(elapsed));
        if (userIsIdle || elapsed == TimeSpan.Zero) return;

        _activeDuration += elapsed > _maximumSampleDuration ? _maximumSampleDuration : elapsed;
    }
}
