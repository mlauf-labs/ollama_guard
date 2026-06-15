using System.Diagnostics;
using OllamaGuard.Abstractions;

namespace OllamaGuard.Services;

/// <summary>
/// Firewall gate that triggers pre-registered, elevated scheduled tasks via <c>schtasks /run</c>.
/// The tasks (created once by scripts/setup.ps1, running with highest privileges) add/remove an
/// inbound block rule on the Ollama port. This lets OllamaGuard itself run unprivileged — no UAC
/// prompt when toggling.
/// </summary>
public sealed class ScheduledTaskFirewallGate : IFirewallGate
{
    public const string BlockTaskName = "OllamaGuard-Block";
    public const string UnblockTaskName = "OllamaGuard-Unblock";

    private readonly LogService _log;

    public ScheduledTaskFirewallGate(LogService log) => _log = log;

    public bool IsConfigured() =>
        QueryTaskExists(BlockTaskName) && QueryTaskExists(UnblockTaskName);

    public void Block() => RunTask(BlockTaskName);

    public void Unblock() => RunTask(UnblockTaskName);

    private void RunTask(string taskName)
    {
        try
        {
            using Process? p = Process.Start(new ProcessStartInfo
            {
                FileName = "schtasks.exe",
                Arguments = $"/run /tn \"{taskName}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            });

            if (p is null)
            {
                _log.Error($"Could not launch schtasks for '{taskName}'.");
                return;
            }

            p.WaitForExit(10000);
            if (p.ExitCode != 0)
            {
                _log.Warn($"Firewall task '{taskName}' returned exit code {p.ExitCode}. Run scripts/setup.ps1 as admin?");
            }
            else
            {
                _log.Debug($"Triggered firewall task '{taskName}'.");
            }
        }
        catch (Exception ex)
        {
            _log.Error($"Failed to trigger firewall task '{taskName}': {ex.Message}");
        }
    }

    private static bool QueryTaskExists(string taskName)
    {
        try
        {
            using Process? p = Process.Start(new ProcessStartInfo
            {
                FileName = "schtasks.exe",
                Arguments = $"/query /tn \"{taskName}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            });

            if (p is null)
            {
                return false;
            }

            p.WaitForExit(10000);
            return p.ExitCode == 0;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
