using System.ComponentModel;
using System.Diagnostics;

namespace AL.Agents;

/// <summary>Whether the process of a run still exists, whichever host owns it.</summary>
public static class AgentRunProcess
{
    /// <summary>A process ID is reused, so the start time has to match as well.</summary>
    public static bool IsRunning(AgentRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        try
        {
            using var process = Process.GetProcessById(run.ProcessId);
            return process.StartTime.ToUniversalTime().Ticks == run.ProcessStartedUtcTicks;
        }
        catch (Exception failure) when (failure is ArgumentException or InvalidOperationException or Win32Exception
            or NotSupportedException)
        {
            return false;
        }
    }
}
