using System.Runtime.InteropServices;

namespace OllamaGuard.Windows.Platform;

/// <summary>
/// Releases the process working set back to the OS via <c>EmptyWorkingSet</c>. A WPF tray app
/// accumulates a large working set from startup JIT and window creation but is idle almost all the
/// time; trimming after those spikes keeps the physical-RAM footprint tiny (pages re-fault on demand
/// the next time they are touched). Committed (private) memory is unaffected.
/// </summary>
public sealed class MemoryTrimmer
{
    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("psapi.dll", SetLastError = true)]
    private static extern bool EmptyWorkingSet(IntPtr hProcess);

    public void Trim()
    {
        try
        {
            EmptyWorkingSet(GetCurrentProcess());
        }
        catch (Exception)
        {
            // Best effort — trimming is an optimization, never a correctness requirement.
        }
    }
}
