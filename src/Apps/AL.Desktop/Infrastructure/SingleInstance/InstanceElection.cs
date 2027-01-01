namespace AL.Desktop;

/// <summary>A named mutex that one process of the user holds. It belongs to the thread that took it.</summary>
internal sealed class InstanceElection(string name) : IDisposable
{
    private Mutex? mutex;

    internal bool Held { get; private set; }

    /// <summary>True when this process is the one from now on.</summary>
    internal bool TryTake()
    {
        if (Held) return true;
        // Opened here and not once: a mutex this process may not open is gone when its owner ends.
        mutex ??= Open(name);
        if (mutex is null) return false;
        try { Held = mutex.WaitOne(0); }
        // The owner ended without giving it back, for example after a crash.
        catch (AbandonedMutexException) { Held = true; }
        return Held;
    }

    public void Dispose()
    {
        if (Held) mutex!.ReleaseMutex();
        Held = false;
        mutex?.Dispose();
        mutex = null;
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
