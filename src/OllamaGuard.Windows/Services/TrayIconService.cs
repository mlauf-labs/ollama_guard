using System.Windows;
using System.Windows.Controls;
using Hardcodet.Wpf.TaskbarNotification;
using OllamaGuard.Models;

namespace OllamaGuard.Services;

/// <summary>
/// Owns the system-tray icon and its context menu. Created programmatically so the app runs
/// window-less in the tray. Raises actions the host wires to the engine.
/// </summary>
public sealed class TrayIconService : IDisposable
{
    private readonly TaskbarIcon _icon;
    private readonly MenuItem _statusItem;
    private readonly MenuItem _forceGamingItem;
    private readonly MenuItem _autoDetectItem;

    public TrayIconService()
    {
        _icon = new TaskbarIcon
        {
            ToolTipText = "OllamaGuard",
            Visibility = Visibility.Visible,
        };

        TrySetIcon();

        _statusItem = new MenuItem { Header = "Ollama: —", IsEnabled = false };

        _forceGamingItem = new MenuItem { Header = "Force gaming mode", IsCheckable = true };
        _forceGamingItem.Click += (_, _) => ToggleForceGamingRequested?.Invoke();

        _autoDetectItem = new MenuItem { Header = "Auto gaming detection", IsCheckable = true };
        _autoDetectItem.Click += (_, _) => ToggleAutoDetectRequested?.Invoke();

        var settingsItem = new MenuItem { Header = "Settings…" };
        settingsItem.Click += (_, _) => OpenSettingsRequested?.Invoke();

        var exitItem = new MenuItem { Header = "Exit" };
        exitItem.Click += (_, _) => ExitRequested?.Invoke();

        var menu = new ContextMenu();
        menu.Items.Add(_statusItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(_forceGamingItem);
        menu.Items.Add(_autoDetectItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(settingsItem);
        menu.Items.Add(exitItem);
        _icon.ContextMenu = menu;

        _icon.TrayMouseDoubleClick += (_, _) => OpenSettingsRequested?.Invoke();
    }

    public event Action? ToggleForceGamingRequested;

    public event Action? ToggleAutoDetectRequested;

    public event Action? OpenSettingsRequested;

    public event Action? ExitRequested;

    public void UpdateState(GuardState state, bool manualForce, bool autoDetect)
    {
        _statusItem.Header = state switch
        {
            GuardState.Online => "Ollama: Online",
            GuardState.PausedGaming => "Ollama: Paused (gaming)",
            GuardState.PausedManual => "Ollama: Paused (manual)",
            _ => "Ollama: —",
        };
        _forceGamingItem.IsChecked = manualForce;
        _autoDetectItem.IsChecked = autoDetect;

        _icon.ToolTipText = _statusItem.Header.ToString();
    }

    public void ShowBalloon(string title, string message, BalloonIcon icon = BalloonIcon.Info) =>
        _icon.ShowBalloonTip(title, message, icon);

    private void TrySetIcon()
    {
        try
        {
            var uri = new Uri("pack://application:,,,/Assets/tray.ico", UriKind.Absolute);
            System.Windows.Resources.StreamResourceInfo? info = Application.GetResourceStream(uri);
            if (info?.Stream is { } stream)
            {
                _icon.Icon = new System.Drawing.Icon(stream);
            }
        }
        catch (Exception)
        {
            // Fall back to no custom icon rather than crashing the tray.
        }
    }

    public void Dispose() => _icon.Dispose();
}
