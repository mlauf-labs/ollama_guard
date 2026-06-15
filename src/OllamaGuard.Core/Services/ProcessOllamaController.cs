using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using OllamaGuard.Abstractions;
using OllamaGuard.Models;

namespace OllamaGuard.Services;

/// <summary>
/// Controls Ollama by stopping/starting its processes. The Windows Ollama install runs two
/// user-level processes: "ollama app.exe" (the tray GUI, which respawns the backend) and
/// "ollama.exe" (the serve backend). To stop reliably we kill the app first, then the backend;
/// to start we launch the app, which brings the backend back up. No admin rights required.
/// </summary>
public sealed class ProcessOllamaController : IOllamaController
{
    // Process names as reported by the OS (no ".exe").
    private const string AppProcessName = "ollama app";
    private const string ServeProcessName = "ollama";

    private readonly Func<GuardSettings> _settings;
    private readonly LogService _log;

    public ProcessOllamaController(Func<GuardSettings> settings, LogService log)
    {
        _settings = settings;
        _log = log;
    }

    public void Stop()
    {
        // App first so it does not respawn the backend we are about to kill.
        KillByName(AppProcessName);
        KillByName(ServeProcessName);
    }

    public void Start()
    {
        if (IsRunning())
        {
            return;
        }

        string? appPath = ResolveAppPath();
        if (appPath is null)
        {
            _log.Error("Cannot start Ollama: 'ollama app.exe' not found. Set its path in settings.");
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = appPath,
                UseShellExecute = true,
                WindowStyle = ProcessWindowStyle.Hidden,
            });
            _log.Info($"Started Ollama ({appPath}).");
        }
        catch (Exception ex)
        {
            _log.Error($"Failed to start Ollama: {ex.Message}");
        }
    }

    public bool IsRunning() =>
        Process.GetProcessesByName(ServeProcessName).Length > 0
        || Process.GetProcessesByName(AppProcessName).Length > 0;

    public bool IsHealthy()
    {
        int port = _settings().OllamaPort;
        try
        {
            using var client = new TcpClient();
            IAsyncResult ar = client.BeginConnect("127.0.0.1", port, null, null);
            bool connected = ar.AsyncWaitHandle.WaitOne(TimeSpan.FromSeconds(2));
            if (connected)
            {
                client.EndConnect(ar);
            }

            return connected && client.Connected;
        }
        catch (SocketException)
        {
            return false;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private void KillByName(string processName)
    {
        foreach (Process p in Process.GetProcessesByName(processName))
        {
            try
            {
                p.Kill(entireProcessTree: true);
                p.WaitForExit(5000);
                _log.Debug($"Stopped process {processName} (pid {p.Id}).");
            }
            catch (Exception ex)
            {
                _log.Warn($"Could not stop {processName} (pid {p.Id}): {ex.Message}");
            }
            finally
            {
                p.Dispose();
            }
        }
    }

    private string? ResolveAppPath()
    {
        string configured = _settings().OllamaAppPath;
        if (!string.IsNullOrWhiteSpace(configured) && File.Exists(configured))
        {
            return configured;
        }

        string localApp = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Programs", "Ollama", "ollama app.exe");
        if (File.Exists(localApp))
        {
            return localApp;
        }

        // Last resort: rely on PATH resolution by the shell.
        return "ollama app.exe";
    }
}
