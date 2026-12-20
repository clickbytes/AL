using System.Diagnostics;
namespace AL.Desktop;

// Entry of the hidden helper mode: AL.Desktop.exe --dev-stress ... Silent, no Avalonia, exits at the deadline.
internal static class StressRunner
{
    internal static int Run(string[] args)
    {
        var parsed = StressArguments.Parse(args);
        if (parsed.Spec is not { } spec) return 2;
        var stop = new StressStop(spec);
        try
        {
            switch (spec.Kind)
            {
                case StressKind.Cpu:
                    TryLowerPriority();
                    StressCpuLoad.Run(spec, stop);
                    break;
                case StressKind.Memory: StressMemoryLoad.Run(spec, stop); break;
                case StressKind.Processes: StressProcessLoad.Run(spec, stop); break;
                default: stop.WaitUntilRequested(); break;
            }
        }
        finally
        {
            // Idle children leave the marker to the parent so that all of them see it.
            if (spec.Kind != StressKind.Idle) StressPaths.ClearStop(spec);
        }
        return 0;
    }

    // Keeps the machine usable while the load runs; the CPU time counted by the job is unchanged.
    private static void TryLowerPriority()
    {
        try { Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.BelowNormal; }
        catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception) { }
    }
}
