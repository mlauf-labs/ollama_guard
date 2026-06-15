namespace OllamaGuard.Abstractions;

/// <summary>
/// Reports whether the Ollama server is currently handling network traffic, used to decide whether
/// to keep the PC awake.
/// </summary>
public interface IActivityProbe
{
    /// <summary>True if there is at least one established TCP connection on the given port.</summary>
    bool IsBusy(int port);
}
