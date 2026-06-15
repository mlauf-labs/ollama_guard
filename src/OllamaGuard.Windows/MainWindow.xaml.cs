using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using OllamaGuard.Models;
using OllamaGuard.Services;

namespace OllamaGuard;

public partial class MainWindow : Window
{
    private readonly GuardEngine _engine;
    private readonly LogService _log;
    private readonly ObservableCollection<string> _logLines = new();

    public MainWindow(GuardEngine engine, LogService log, SettingsService settingsService)
    {
        InitializeComponent();
        _engine = engine;
        _log = log;

        LogList.ItemsSource = _logLines;
        foreach (LogEntry entry in _log.Snapshot())
        {
            _logLines.Add(entry.Display);
        }

        _log.EntryAdded += OnLogEntry;
        _engine.StateChanged += OnStateChanged;

        ReloadFromEngine();
    }

    public void ReloadFromEngine()
    {
        GuardSettings s = _engine.CurrentSettings;

        ChkAuto.IsChecked = s.AutoGamingDetection;
        ChkFullscreen.IsChecked = s.UseFullscreenDetection;
        TxtWatchlist.Text = string.Join(Environment.NewLine, s.GameProcessNames);
        TxtPauseDelay.Text = s.PauseDelaySeconds.ToString(CultureInfo.InvariantCulture);
        TxtResumeDelay.Text = s.ResumeDelaySeconds.ToString(CultureInfo.InvariantCulture);
        TxtDrain.Text = s.DrainSeconds.ToString(CultureInfo.InvariantCulture);
        ChkFirewall.IsChecked = s.UseFirewallGate;
        ChkPreventSleep.IsChecked = s.PreventSleepWhileBusy;
        TxtSleepGrace.Text = s.SleepInhibitGraceSeconds.ToString(CultureInfo.InvariantCulture);
        ChkAwayMode.IsChecked = s.UseAwayMode;
        TxtPort.Text = s.OllamaPort.ToString(CultureInfo.InvariantCulture);
        TxtAppPath.Text = s.OllamaAppPath;
        ChkAutostart.IsChecked = s.StartWithWindows;

        UpdateStateLabel();
        UpdateFirewallStatus();
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        GuardSettings s = _engine.CurrentSettings;

        s.AutoGamingDetection = ChkAuto.IsChecked == true;
        s.UseFullscreenDetection = ChkFullscreen.IsChecked == true;
        s.GameProcessNames = ParseWatchlist(TxtWatchlist.Text);
        s.PauseDelaySeconds = ParseInt(TxtPauseDelay.Text, s.PauseDelaySeconds);
        s.ResumeDelaySeconds = ParseInt(TxtResumeDelay.Text, s.ResumeDelaySeconds);
        s.DrainSeconds = ParseInt(TxtDrain.Text, s.DrainSeconds);
        s.UseFirewallGate = ChkFirewall.IsChecked == true;
        s.PreventSleepWhileBusy = ChkPreventSleep.IsChecked == true;
        s.SleepInhibitGraceSeconds = ParseInt(TxtSleepGrace.Text, s.SleepInhibitGraceSeconds);
        s.UseAwayMode = ChkAwayMode.IsChecked == true;
        s.OllamaPort = ParseInt(TxtPort.Text, s.OllamaPort);
        s.OllamaAppPath = TxtAppPath.Text.Trim();
        s.StartWithWindows = ChkAutostart.IsChecked == true;

        _engine.ApplySettings(s);
        TxtStatus.Text = "Settings saved.";
        UpdateFirewallStatus();
    }

    private async void OnForceGaming(object sender, RoutedEventArgs e)
    {
        try
        {
            await _engine.ToggleManualAsync();
        }
        catch (Exception ex)
        {
            _log.Error($"Toggle failed: {ex.Message}");
        }

        UpdateStateLabel();
    }

    private async void OnSetupFirewall(object sender, RoutedEventArgs e)
    {
        string? script = ResolveSetupScript();
        if (script is null)
        {
            TxtStatus.Text = "setup.ps1 was not found next to the application.";
            return;
        }

        int port = ParseInt(TxtPort.Text, _engine.CurrentSettings.OllamaPort);

        try
        {
            BtnSetupFirewall.IsEnabled = false;
            TxtStatus.Text = "Launching firewall setup — confirm the UAC prompt…";

            // UseShellExecute + the "runas" verb triggers the UAC elevation prompt; OllamaGuard
            // itself stays unprivileged.
            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                Arguments = $"-ExecutionPolicy Bypass -NoProfile -File \"{script}\" -Port {port}",
                UseShellExecute = true,
                Verb = "runas",
            };

            Process? p = Process.Start(psi);
            if (p is not null)
            {
                await Task.Run(p.WaitForExit);
            }

            UpdateFirewallStatus();
            TxtStatus.Text = _engine.IsFirewallConfigured
                ? "Firewall setup complete — the gate is ready."
                : "Firewall setup did not finish (check the elevated window).";
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            TxtStatus.Text = "Firewall setup cancelled (UAC declined).";
        }
        catch (Exception ex)
        {
            _log.Error($"Firewall setup failed: {ex.Message}");
            TxtStatus.Text = $"Firewall setup failed: {ex.Message}";
        }
        finally
        {
            BtnSetupFirewall.IsEnabled = true;
        }
    }

    private void OnOpenLogs(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = _log.LogDirectory,
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            _log.Warn($"Could not open log folder: {ex.Message}");
        }
    }

    private void OnLogEntry(LogEntry entry) =>
        Dispatcher.Invoke(() =>
        {
            _logLines.Add(entry.Display);
            while (_logLines.Count > 500)
            {
                _logLines.RemoveAt(0);
            }

            if (LogList.Items.Count > 0)
            {
                LogList.ScrollIntoView(LogList.Items[^1]);
            }
        });

    private void OnStateChanged() => Dispatcher.Invoke(UpdateStateLabel);

    private void UpdateStateLabel()
    {
        TxtState.Text = _engine.State switch
        {
            GuardState.Online => "Online",
            GuardState.PausedGaming => "Paused (gaming)",
            GuardState.PausedManual => "Paused (manual)",
            _ => "—",
        };
        BtnForce.Content = _engine.ManualForce ? "Resume (clear force)" : "Force gaming";
    }

    private void UpdateFirewallStatus()
    {
        bool configured = _engine.IsFirewallConfigured;
        TxtFirewallStatus.Text = configured
            ? "Firewall tasks: configured ✓"
            : "Firewall tasks: NOT configured — run scripts/setup.ps1 as admin.";
        TxtFirewallStatus.Foreground = configured
            ? System.Windows.Media.Brushes.Green
            : System.Windows.Media.Brushes.OrangeRed;
        BtnSetupFirewall.Content = configured
            ? "Re-run firewall setup (admin)…"
            : "Set up firewall (admin)…";
    }

    /// <summary>
    /// Finds setup.ps1 next to the exe (production layout) or under a scripts\ folder, walking a
    /// few directories up so it also works when running from bin\Debug during development.
    /// </summary>
    private static string? ResolveSetupScript()
    {
        string? exeDir = Path.GetDirectoryName(Environment.ProcessPath);
        if (string.IsNullOrEmpty(exeDir))
        {
            return null;
        }

        var candidates = new List<string>
        {
            Path.Combine(exeDir, "setup.ps1"),
            Path.Combine(exeDir, "scripts", "setup.ps1"),
        };

        var dir = new DirectoryInfo(exeDir);
        for (int i = 0; i < 6 && dir is not null; i++)
        {
            candidates.Add(Path.Combine(dir.FullName, "scripts", "setup.ps1"));
            dir = dir.Parent;
        }

        return candidates.FirstOrDefault(File.Exists);
    }

    private static string[] ParseWatchlist(string text) =>
        text.Split(['\n', '\r', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static int ParseInt(string text, int fallback) =>
        int.TryParse(text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) && v >= 0
            ? v
            : fallback;

    /// <summary>Hide to tray instead of exiting; the tray menu provides Exit.</summary>
    protected override void OnClosing(CancelEventArgs e)
    {
        if (!App.IsShuttingDown)
        {
            e.Cancel = true;
            Hide();

            // The window's WPF visuals stay allocated for reuse; page them out while hidden.
            (Application.Current as App)?.TrimWorkingSet();
            return;
        }

        _log.EntryAdded -= OnLogEntry;
        _engine.StateChanged -= OnStateChanged;
        base.OnClosing(e);
    }
}
