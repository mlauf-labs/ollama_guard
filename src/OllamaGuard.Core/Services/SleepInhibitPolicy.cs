namespace OllamaGuard.Services;

/// <summary>
/// Pure decision logic for keeping the PC awake: awake while the server is online, the feature is
/// enabled and there has been activity within the grace window. Tracks the last-busy time so a brief
/// gap between requests does not immediately allow sleep.
/// </summary>
public sealed class SleepInhibitPolicy
{
    private readonly Func<DateTimeOffset> _clock;
    private DateTimeOffset _lastBusy = DateTimeOffset.MinValue;

    public SleepInhibitPolicy(Func<DateTimeOffset>? clock = null) =>
        _clock = clock ?? (() => DateTimeOffset.UtcNow);

    public bool ShouldKeepAwake(bool serverOnline, bool enabled, bool busyNow, int graceSeconds)
    {
        DateTimeOffset now = _clock();
        if (busyNow)
        {
            _lastBusy = now;
        }

        if (!enabled || !serverOnline || _lastBusy == DateTimeOffset.MinValue)
        {
            return false;
        }

        return (now - _lastBusy).TotalSeconds <= graceSeconds;
    }
}
