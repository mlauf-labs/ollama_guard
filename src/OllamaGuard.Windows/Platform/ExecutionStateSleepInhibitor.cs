using System.Runtime.InteropServices;
using OllamaGuard.Abstractions;

namespace OllamaGuard.Windows.Platform;

/// <summary>
/// Keeps the machine awake via <c>SetThreadExecutionState</c>. <c>ES_CONTINUOUS</c> makes the
/// request persist until cleared; re-asserting it on every tick also refreshes the idle timer.
/// Must be called from a long-lived thread (the WPF dispatcher thread) — the request is released if
/// the setting thread exits.
/// </summary>
public sealed class ExecutionStateSleepInhibitor : ISleepInhibitor
{
    [Flags]
    private enum ExecutionState : uint
    {
        Continuous = 0x80000000,
        SystemRequired = 0x00000001,
        AwayModeRequired = 0x00000040,
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern ExecutionState SetThreadExecutionState(ExecutionState esFlags);

    private bool _active;

    public void Apply(bool keepAwake, bool useAwayMode)
    {
        if (keepAwake)
        {
            ExecutionState flags = ExecutionState.Continuous | ExecutionState.SystemRequired;
            if (useAwayMode)
            {
                flags |= ExecutionState.AwayModeRequired;
            }

            SetThreadExecutionState(flags);
            _active = true;
        }
        else if (_active)
        {
            // Release: continuous with no other flags clears the standing request.
            SetThreadExecutionState(ExecutionState.Continuous);
            _active = false;
        }
    }
}
