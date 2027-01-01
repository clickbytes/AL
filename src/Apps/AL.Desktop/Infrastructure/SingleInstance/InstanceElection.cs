namespace AL.Desktop;

/// <summary>A named mutex that one process of the user holds. It belongs to the thread that took it.</summary>
internal sealed class InstanceElection(string name) : IDisposable
{
    private readonly Mutex? mutex = Open(name);
    private bool held;

    /// <summary>True when this process is the one from now on.</summary>
    internal bool TryTake()
    {
        if (held || mutex is null) return held;
        try { held = mutex.WaitOne(0); }
        // The owner ended without giving it back, for example after a crash.
        catch (AbandonedMutexException) { held = true; }
        return held;
    }

    public void Dispose()
    {
        if (held) mutex!.ReleaseMutex();
        held = false;
        mutex?.Dispose();
    }

    // A process with more rights keeps its mutex to itself. Then this one can only ask it through the pipe.
    private static Mutex? Open(string name)
    {
        try
        {
            return new Mutex(false, name,
                new NamedWaitHandleOptions { CurrentUserOnly = true, CurrentSessionOnly = true });
        }
        catch (Exception failure) when (failure is UnauthorizedAccessException or IOException
            or WaitHandleCannotBeOpenedException)
        {
            System.Diagnostics.Trace.TraceWarning("The instance mutex is unavailable: {0}", failure.Message);
            return null;
        }
    }
}
