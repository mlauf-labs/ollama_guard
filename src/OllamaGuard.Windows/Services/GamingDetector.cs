using System.Diagnostics;
using System.Runtime.InteropServices;
using OllamaGuard.Models;

namespace OllamaGuard.Services;

/// <summary>
/// Produces the instantaneous "is the user gaming" signal:
/// <list type="bullet">
///   <item>A fullscreen DirectX game / presentation mode (via <c>SHQueryUserNotificationState</c>).</item>
///   <item>Any process from the user's watchlist running (for borderless-windowed games).</item>
/// </list>
/// Debouncing/hysteresis lives in <see cref="GuardEngine"/>; this only reads the current state.
/// </summary>
public sealed class GamingDetector
{
    private enum QueryUserNotificationState
    {
        NotPresent = 1,
        Busy = 2,
        RunningD3dFullScreen = 3,
        PresentationMode = 4,
        AcceptsNotifications = 5,
        QuietTime = 6,
        App = 7,
    }

    [DllImport("shell32.dll", SetLastError = true)]
    private static extern int SHQueryUserNotificationState(out QueryUserNotificationState state);

    public bool IsGaming(GuardSettings settings)
    {
        if (settings.UseFullscreenDetection && IsFullscreenAppActive())
        {
            return true;
        }

        if (settings.GameProcessNames.Length > 0)
        {
            // GetProcesses() hands back Process objects that hold OS handles; dispose them so the
            // 5-second polling loop does not leak handles over a long session.
            Process[] processes = Process.GetProcesses();
            try
            {
                if (MatchesWatchlist(processes.Select(p => p.ProcessName), settings.GameProcessNames))
                {
                    return true;
                }
            }
            finally
            {
                foreach (Process p in processes)
                {
                    p.Dispose();
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Pure, testable watchlist match: case-insensitive, ".exe" suffix ignored on both sides.
    /// </summary>
    public static bool MatchesWatchlist(IEnumerable<string> runningProcessNames, string[] watchlist)
    {
        var wanted = watchlist
            .Select(Normalize)
            .Where(n => n.Length > 0)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (wanted.Count == 0)
        {
            return false;
        }

        return runningProcessNames.Select(Normalize).Any(wanted.Contains);

        static string Normalize(string name)
        {
            name = name.Trim();
            if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                name = name[..^4];
            }

            return name;
        }
    }

    private static bool IsFullscreenAppActive()
    {
        try
        {
            if (SHQueryUserNotificationState(out QueryUserNotificationState state) != 0)
            {
                return false;
            }

            return state is QueryUserNotificationState.Busy
                or QueryUserNotificationState.RunningD3dFullScreen
                or QueryUserNotificationState.PresentationMode;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
