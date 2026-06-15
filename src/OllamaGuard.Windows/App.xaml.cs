using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Hardcodet.Wpf.TaskbarNotification;
using OllamaGuard.Models;
using OllamaGuard.Services;
using OllamaGuard.Windows.Platform;

namespace OllamaGuard;

public partial class App : Application
{
    private const string MutexName = "OllamaGuard.SingleInstance.{B7F1A4C9-2E6D-4A53-9F0C-1D8E7A2B6C44}";

    private Mutex? _singleInstanceMutex;
    private LogService? _log;
    private SettingsService? _settingsService;
    private GuardEngine? _engine;
    private GamingDetector? _detector;
    private TcpActivityProbe? _activity;
    private SleepInhibitPolicy? _sleepPolicy;
    private ExecutionStateSleepInhibitor? _sleepInhibitor;
    private readonly MemoryTrimmer _trimmer = new();
    private TrayIconService? _tray;
    private MainWindow? _window;
    private DispatcherTimer? _timer;
    private GuardState _lastState = GuardState.Online;

    public static bool IsShuttingDown { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstanceMutex = new Mutex(initiallyOwned: true, MutexName, out bool createdNew);
        if (!createdNew)
        {
            MessageBox.Show(
                "OllamaGuard is already running (check the system tray).",
                "OllamaGuard",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            Shutdown();
            return;
        }

        _log = new LogService();
        _settingsService = new SettingsService();
        var autostart = new RegistryAutostartService();
        var ollama = new ProcessOllamaController(() => _engine!.CurrentSettings, _log);
        var firewall = new ScheduledTaskFirewallGate(_log);
        _engine = new GuardEngine(ollama, firewall, autostart, _settingsService, _log);
        _detector = new GamingDetector();
        _activity = new TcpActivityProbe();
        _sleepPolicy = new SleepInhibitPolicy();
        _sleepInhibitor = new ExecutionStateSleepInhibitor();

        _engine.StateChanged += OnEngineStateChanged;
        _engine.Start();

        _tray = new TrayIconService();
        _tray.ToggleForceGamingRequested += () => RunGuard(() => _engine!.ToggleManualAsync());
        _tray.ToggleAutoDetectRequested += ToggleAutoDetect;
        _tray.OpenSettingsRequested += ShowSettingsWindow;
        _tray.ExitRequested += ExitApplication;

        RefreshTray();

        if (_engine.CurrentSettings.UseFirewallGate && !firewall.IsConfigured())
        {
            _tray.ShowBalloon(
                "OllamaGuard",
                "Firewall gate is enabled but not set up. Run scripts/setup.ps1 as admin, or disable it in Settings.",
                BalloonIcon.Warning);
        }

        StartDetectionLoop();

        // Release the startup working set (JIT, framework init) once the UI is idle.
        Dispatcher.BeginInvoke(new Action(() => _trimmer.Trim()), DispatcherPriority.ApplicationIdle);
    }

    /// <summary>Releases the process working set; called after the startup/window/pause spikes.</summary>
    internal void TrimWorkingSet() => _trimmer.Trim();

    private void StartDetectionLoop()
    {
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _timer.Tick += async (_, _) =>
        {
            try
            {
                GuardSettings s = _engine!.CurrentSettings;
                bool gaming = _detector!.IsGaming(s);
                await _engine.TickAsync(gaming);

                // Keep the PC awake while Ollama is online and actively serving requests. Skip the
                // TCP-table scan entirely while paused/gaming (Ollama is stopped, nothing to detect)
                // and when the feature is off — this keeps the per-tick cost near zero while gaming.
                bool online = _engine.State == GuardState.Online;
                bool busy = online && s.PreventSleepWhileBusy && _activity!.IsBusy(s.OllamaPort);
                bool keepAwake = _sleepPolicy!.ShouldKeepAwake(
                    online,
                    s.PreventSleepWhileBusy,
                    busy,
                    s.SleepInhibitGraceSeconds);
                _sleepInhibitor!.Apply(keepAwake, s.UseAwayMode);

                // Poll less often while paused/gaming — resume is gated by ResumeDelaySeconds anyway,
                // so slower polling costs nothing but halves wakeups exactly while a game runs.
                _timer!.Interval = TimeSpan.FromSeconds(online ? 5 : 10);
            }
            catch (Exception ex)
            {
                _log?.Error($"Detection tick failed: {ex.Message}");
            }
        };
        _timer.Start();
    }

    private void OnEngineStateChanged()
    {
        Dispatcher.Invoke(() =>
        {
            RefreshTray();

            GuardState now = _engine!.State;
            if (now != _lastState)
            {
                bool pausedNow = now != GuardState.Online;
                bool wasPaused = _lastState != GuardState.Online;
                if (pausedNow && !wasPaused)
                {
                    _tray?.ShowBalloon("OllamaGuard", "Ollama paused — GPU freed for gaming.");

                    // Entering gaming/pause: shrink to a minimal footprint for the gaming session.
                    _trimmer.Trim();
                }
                else if (!pausedNow && wasPaused)
                {
                    _tray?.ShowBalloon("OllamaGuard", "Ollama back online — network access restored.");
                }

                _lastState = now;
            }
        });
    }

    private void RefreshTray()
    {
        GuardSettings s = _engine!.CurrentSettings;
        _tray?.UpdateState(_engine.State, _engine.ManualForce, s.AutoGamingDetection);
    }

    private void ToggleAutoDetect()
    {
        GuardSettings s = _engine!.CurrentSettings;
        s.AutoGamingDetection = !s.AutoGamingDetection;
        _engine.ApplySettings(s);
        RunGuard(() => _engine.TickAsync(_detector!.IsGaming(s)));
        RefreshTray();
    }

    private void ShowSettingsWindow()
    {
        _window ??= new MainWindow(_engine!, _log!, _settingsService!);
        _window.ReloadFromEngine();

        if (!_window.IsVisible)
        {
            _window.Show();
        }

        if (_window.WindowState == WindowState.Minimized)
        {
            _window.WindowState = WindowState.Normal;
        }

        _window.Activate();
        _window.Topmost = true;
        _window.Topmost = false;
    }

    private static async void RunGuard(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception)
        {
            // Engine logs its own failures; never let a fire-and-forget crash the app.
        }
    }

    private void ExitApplication()
    {
        IsShuttingDown = true;
        _window?.Close();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        IsShuttingDown = true;
        _timer?.Stop();
        _sleepInhibitor?.Apply(keepAwake: false, useAwayMode: false);
        _tray?.Dispose();
        _engine?.Dispose();
        _log?.Dispose();

        if (_singleInstanceMutex is not null)
        {
            try
            {
                _singleInstanceMutex.ReleaseMutex();
            }
            catch (ApplicationException)
            {
                // Not owned (duplicate-instance path); ignore.
            }

            _singleInstanceMutex.Dispose();
        }

        base.OnExit(e);
    }
}
