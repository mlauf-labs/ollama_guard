namespace OllamaGuard.Models;

/// <summary>
/// All user-configurable settings, persisted as JSON (see <see cref="Services.SettingsService"/>).
/// Defaults reflect the typical setup: auto-detect fullscreen games, gate the network via the
/// Windows firewall (through elevated scheduled tasks) and stop the Ollama processes to free the GPU.
/// </summary>
public sealed class GuardSettings
{
    /// <summary>Master switch for automatic gaming detection. When false, only the manual toggle pauses.</summary>
    public bool AutoGamingDetection { get; set; } = true;

    /// <summary>Detect fullscreen DirectX games / presentation mode via the OS notification state.</summary>
    public bool UseFullscreenDetection { get; set; } = true;

    /// <summary>
    /// Extra process names (with or without ".exe") that count as "gaming" when running — for
    /// borderless-windowed games that do not report true D3D fullscreen. Case-insensitive.
    /// </summary>
    public string[] GameProcessNames { get; set; } = [];

    /// <summary>How long the gaming signal must hold before pausing (anti-flicker).</summary>
    public int PauseDelaySeconds { get; set; } = 10;

    /// <summary>How long the gaming signal must be absent before resuming (anti-flicker).</summary>
    public int ResumeDelaySeconds { get; set; } = 30;

    /// <summary>
    /// Seconds to wait after blocking the network (firewall) before killing Ollama, so an in-flight
    /// request can drain instead of being aborted mid-generation.
    /// </summary>
    public int DrainSeconds { get; set; } = 5;

    /// <summary>
    /// Gate network access via the Windows firewall (elevated scheduled tasks) in addition to
    /// stopping the process. When false, only the process is stopped/started.
    /// </summary>
    public bool UseFirewallGate { get; set; } = true;

    /// <summary>The TCP port Ollama listens on.</summary>
    public int OllamaPort { get; set; } = 11434;

    /// <summary>
    /// Optional explicit path to "ollama app.exe". Empty = auto-discover under
    /// %LOCALAPPDATA%\Programs\Ollama or the PATH.
    /// </summary>
    public string OllamaAppPath { get; set; } = string.Empty;

    /// <summary>
    /// Keep the PC awake (no idle sleep) while Ollama is actively serving requests. Windows decides
    /// sleep by input-idle time, not CPU/GPU load, so a long headless generation can otherwise be
    /// interrupted by standby.
    /// </summary>
    public bool PreventSleepWhileBusy { get; set; } = true;

    /// <summary>How long to keep the PC awake after the last activity drops (anti-flicker bridge).</summary>
    public int SleepInhibitGraceSeconds { get; set; } = 60;

    /// <summary>
    /// Also request "away mode" (ES_AWAYMODE_REQUIRED): the PC keeps running but turns the display
    /// off and appears asleep. Off by default; plain system-required is enough for a headless server.
    /// </summary>
    public bool UseAwayMode { get; set; }

    /// <summary>Start OllamaGuard automatically at login (HKCU Run key).</summary>
    public bool StartWithWindows { get; set; }

    public GuardSettings Clone()
    {
        var copy = (GuardSettings)MemberwiseClone();
        copy.GameProcessNames = (string[])GameProcessNames.Clone();
        return copy;
    }
}
