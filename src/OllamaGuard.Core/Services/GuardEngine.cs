using OllamaGuard.Abstractions;
using OllamaGuard.Models;

namespace OllamaGuard.Services;

/// <summary>
/// The brain. Debounces the raw "is gaming" signal (anti-flicker), decides the desired state, and
/// drives the combined transition:
/// <list type="bullet">
///   <item>Pause: block the firewall → drain → stop Ollama (frees the GPU).</item>
///   <item>Resume: start Ollama → wait until healthy → unblock the firewall.</item>
/// </list>
/// A manual override always wins over automatic detection. Transitions are serialized so detection
/// ticks cannot overlap a pause/resume in progress.
/// </summary>
public sealed class GuardEngine : IDisposable
{
    private readonly IOllamaController _ollama;
    private readonly IFirewallGate _firewall;
    private readonly IAutostartService _autostart;
    private readonly SettingsService _settingsService;
    private readonly LogService _log;
    private readonly Func<DateTimeOffset> _clock;
    private readonly SemaphoreSlim _transitionGate = new(1, 1);
    private readonly Lock _settingsLock = new();

    // Debounce state.
    private bool _stableGaming;
    private bool _pendingValue;
    private DateTimeOffset _pendingSince;

    private bool _manualForce;
    private GuardSettings _current;

    public GuardEngine(
        IOllamaController ollama,
        IFirewallGate firewall,
        IAutostartService autostart,
        SettingsService settingsService,
        LogService log,
        Func<DateTimeOffset>? clock = null)
    {
        _ollama = ollama;
        _firewall = firewall;
        _autostart = autostart;
        _settingsService = settingsService;
        _log = log;
        _clock = clock ?? (() => DateTimeOffset.UtcNow);
        _current = settingsService.Load();
    }

    public GuardState State { get; private set; } = GuardState.Online;

    /// <summary>True while the user has forced gaming/pause mode (overrides auto-detection).</summary>
    public bool ManualForce => _manualForce;

    /// <summary>True if the firewall gate's supporting scheduled tasks are present.</summary>
    public bool IsFirewallConfigured => _firewall.IsConfigured();

    public event Action? StateChanged;

    public GuardSettings CurrentSettings
    {
        get
        {
            lock (_settingsLock)
            {
                return _current.Clone();
            }
        }
    }

    public void Start()
    {
        State = _ollama.IsRunning() ? GuardState.Online : GuardState.Online;
        _log.Info($"OllamaGuard started. Ollama running={_ollama.IsRunning()}, firewall gate configured={_firewall.IsConfigured()}.");
        if (_current.UseFirewallGate && !_firewall.IsConfigured())
        {
            _log.Warn("Firewall gate enabled but scheduled tasks are missing. Run scripts/setup.ps1 as admin, or disable the firewall gate in settings.");
        }
    }

    public void ApplySettings(GuardSettings updated)
    {
        lock (_settingsLock)
        {
            _current = updated.Clone();
        }

        _settingsService.Save(updated);

        try
        {
            _autostart.Apply(updated.StartWithWindows);
            _log.Info(updated.StartWithWindows ? "Autostart enabled." : "Autostart disabled.");
        }
        catch (Exception ex)
        {
            _log.Error($"Could not update autostart setting: {ex.Message}");
        }

        _log.Info("Settings saved and applied.");
    }

    /// <summary>
    /// Feed one detection sample. <paramref name="rawGamingSignal"/> is the instantaneous reading
    /// (fullscreen game or watchlisted process running). Debounces, then reconciles state.
    /// </summary>
    public async Task TickAsync(bool rawGamingSignal)
    {
        GuardSettings s = CurrentSettings;
        DateTimeOffset now = _clock();

        if (rawGamingSignal == _stableGaming)
        {
            // Steady; cancel any pending flip.
            _pendingValue = rawGamingSignal;
        }
        else
        {
            if (_pendingValue != rawGamingSignal)
            {
                _pendingValue = rawGamingSignal;
                _pendingSince = now;
            }

            int needed = rawGamingSignal ? s.PauseDelaySeconds : s.ResumeDelaySeconds;
            if ((now - _pendingSince).TotalSeconds >= needed)
            {
                _stableGaming = rawGamingSignal;
            }
        }

        await ReconcileAsync(s).ConfigureAwait(false);
    }

    /// <summary>Force gaming/pause mode on or off (manual tray toggle).</summary>
    public async Task SetManualForceAsync(bool force)
    {
        _manualForce = force;
        _log.Info(force ? "Manual gaming mode ON." : "Manual gaming mode OFF.");
        await ReconcileAsync(CurrentSettings).ConfigureAwait(false);
    }

    public Task ToggleManualAsync() => SetManualForceAsync(!_manualForce);

    private async Task ReconcileAsync(GuardSettings s)
    {
        GuardState desired = DecideState(s);
        if (desired == State)
        {
            return;
        }

        await _transitionGate.WaitAsync().ConfigureAwait(false);
        try
        {
            // Re-evaluate after acquiring the gate (state may have changed while waiting).
            desired = DecideState(CurrentSettings);
            if (desired == State)
            {
                return;
            }

            if (desired == GuardState.Online)
            {
                await ResumeAsync(CurrentSettings).ConfigureAwait(false);
            }
            else if (State == GuardState.Online)
            {
                await PauseAsync(CurrentSettings, desired).ConfigureAwait(false);
            }
            else
            {
                // Already paused; only the reason (manual <-> gaming) changed.
                SetState(desired);
            }
        }
        finally
        {
            _transitionGate.Release();
        }
    }

    private GuardState DecideState(GuardSettings s)
    {
        if (_manualForce)
        {
            return GuardState.PausedManual;
        }

        if (s.AutoGamingDetection && _stableGaming)
        {
            return GuardState.PausedGaming;
        }

        return GuardState.Online;
    }

    private async Task PauseAsync(GuardSettings s, GuardState reason)
    {
        _log.Info(reason == GuardState.PausedManual
            ? "Pausing Ollama (manual)…"
            : "Pausing Ollama (gaming detected)…");

        if (s.UseFirewallGate)
        {
            if (_firewall.IsConfigured())
            {
                _firewall.Block();
                if (s.DrainSeconds > 0)
                {
                    // Let an in-flight request drain before we kill the process.
                    await Task.Delay(TimeSpan.FromSeconds(s.DrainSeconds)).ConfigureAwait(false);
                }
            }
            else
            {
                _log.Warn("Firewall gate enabled but not configured; skipping network block.");
            }
        }

        _ollama.Stop();
        _log.Info("Ollama stopped — GPU/VRAM freed.");
        SetState(reason);
    }

    private async Task ResumeAsync(GuardSettings s)
    {
        _log.Info("Resuming Ollama…");
        _ollama.Start();

        // Wait until the server answers before reopening the network, so the fleet only sees it
        // once it can actually serve. Best-effort with a cap.
        for (int i = 0; i < 30; i++)
        {
            if (_ollama.IsHealthy())
            {
                break;
            }

            await Task.Delay(TimeSpan.FromSeconds(1)).ConfigureAwait(false);
        }

        if (s.UseFirewallGate && _firewall.IsConfigured())
        {
            _firewall.Unblock();
        }

        _log.Info("Ollama online — network access restored.");
        SetState(GuardState.Online);
    }

    private void SetState(GuardState state)
    {
        if (State == state)
        {
            return;
        }

        State = state;
        StateChanged?.Invoke();
    }

    public void Dispose() => _transitionGate.Dispose();
}
