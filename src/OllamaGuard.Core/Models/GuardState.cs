namespace OllamaGuard.Models;

/// <summary>
/// The high-level state of the guarded Ollama server.
/// </summary>
public enum GuardState
{
    /// <summary>Ollama is running and reachable from the network (normal operation).</summary>
    Online = 0,

    /// <summary>Paused because a game / fullscreen app was detected (automatic).</summary>
    PausedGaming = 1,

    /// <summary>Paused because the user toggled it manually.</summary>
    PausedManual = 2,
}
