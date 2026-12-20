namespace AL.Desktop;

// Where a run's stop marker lives and whether the run should end now.
internal static class StressPaths
{
    internal static string StopDirectory(StressSpec spec) =>
        spec.StopDirectory ?? Path.Combine(DevMode.Directory, "stress");

    internal static string StopFile(StressSpec spec) => Path.Combine(StopDirectory(spec), spec.RunId + ".stop");

    internal static void RequestStop(StressSpec spec)
    {
        Directory.CreateDirectory(StopDirectory(spec));
        File.WriteAllBytes(StopFile(spec), []);
    }

    internal static void ClearStop(StressSpec spec)
    {
        try { File.Delete(StopFile(spec)); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}

// Ends at the run's duration (never beyond the ceiling) or when the stop marker appears.
internal sealed class StressStop(StressSpec spec)
{
    private readonly long started = Environment.TickCount64;
    private readonly long limitMs = Math.Min(spec.Seconds, StressCeilings.Seconds) * 1000L;
    private readonly string marker = StressPaths.StopFile(spec);
    private volatile bool requested;

    // Cheap to read from worker loops; updated by Poll.
    internal bool Requested => requested;

    internal bool Poll()
    {
        if (!requested && (Environment.TickCount64 - started >= limitMs || File.Exists(marker))) requested = true;
        return requested;
    }

    internal void WaitUntilRequested()
    {
        while (!Poll()) Thread.Sleep(100);
    }
}
