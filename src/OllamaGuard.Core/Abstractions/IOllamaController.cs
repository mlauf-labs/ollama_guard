namespace OllamaGuard.Abstractions;

/// <summary>
/// Controls the local Ollama server lifecycle. The Windows implementation stops/starts the
/// "ollama app.exe" + "ollama.exe" processes, which fully frees GPU/VRAM while gaming.
/// </summary>
public interface IOllamaController
{
    /// <summary>Stops the Ollama processes. Idempotent: safe to call when already stopped.</summary>
    void Stop();

    /// <summary>Starts the Ollama app (which spawns the serve backend). Idempotent.</summary>
    void Start();

    /// <summary>True if an Ollama process is currently running.</summary>
    bool IsRunning();

    /// <summary>True if the server answers on its TCP port (with a short timeout).</summary>
    bool IsHealthy();
}
