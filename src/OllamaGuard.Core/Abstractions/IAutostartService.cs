namespace OllamaGuard.Abstractions;

/// <summary>
/// Registers or unregisters the app to start automatically at login.
/// Windows: HKCU\...\Run registry key.
/// </summary>
public interface IAutostartService
{
    bool IsEnabled();

    /// <summary>Enables or disables autostart. May throw; callers should log on failure.</summary>
    void Apply(bool enabled);
}
