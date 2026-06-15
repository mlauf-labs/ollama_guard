namespace OllamaGuard.Abstractions;

/// <summary>
/// Keeps the machine awake (or lets it sleep again). The Windows implementation uses
/// <c>SetThreadExecutionState</c>.
/// </summary>
public interface ISleepInhibitor
{
    /// <summary>
    /// When <paramref name="keepAwake"/> is true, prevents idle sleep; when false, releases the
    /// request so normal power management resumes. <paramref name="useAwayMode"/> additionally
    /// requests away mode (display off, system keeps running).
    /// </summary>
    void Apply(bool keepAwake, bool useAwayMode);
}
