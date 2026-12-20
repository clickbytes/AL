using System.Diagnostics;
namespace AL.Desktop;

// Process load: re-launches this executable as idle children and keeps them until the stop signal.
internal static class StressProcessLoad
{
    internal static void Run(StressSpec spec, StressStop stop, string? executable = null)
    {
        executable ??= Environment.ProcessPath;
        var children = new List<Process>();
        try
        {
            if (executable is not null)
            {
                var started = Stopwatch.StartNew();
                for (var index = 0; index < spec.Count && !stop.Poll(); index++)
                {
                    // Each child lives at most as long as the parent would.
                    var seconds = Math.Max(1, spec.Seconds - (int)started.Elapsed.TotalSeconds);
                    var child = Launch(executable, spec with { Kind = StressKind.Idle, Seconds = seconds });
                    if (child is not null) children.Add(child);
                }
            }
            stop.WaitUntilRequested();
        }
        finally
        {
            foreach (var child in children)
            {
                try
                {
                    if (!child.WaitForExit(1500)) child.Kill();
                }
                catch (InvalidOperationException) { }
                child.Dispose();
            }
        }
    }

    private static Process? Launch(string executable, StressSpec spec)
    {
        var info = new ProcessStartInfo(executable) { UseShellExecute = false, CreateNoWindow = true };
        foreach (var argument in StressArguments.Serialize(spec)) info.ArgumentList.Add(argument);
        try { return Process.Start(info); }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return null; // a job process limit refuses the launch; the run keeps what it has
        }
    }
}
