namespace AL.Desktop;

// A closing window stays a member of its workspace until its final save ends,
// so a window that saves meanwhile keeps it in the layout.
internal static class PendingFinalSaves
{
    private static readonly HashSet<IWorkspaceWindow> Windows = new(ReferenceEqualityComparer.Instance);
    private static long ended;

    /// <summary>How many final saves have ended. What was read from the saved layouts before the last one is old.</summary>
    internal static long Ended => Interlocked.Read(ref ended);

    internal static bool Contains(IWorkspaceWindow window)
    {
        lock (Windows) return Windows.Contains(window);
    }

    internal static IDisposable Hold(IWorkspaceWindow window)
    {
        lock (Windows) Windows.Add(window);
        return new Release(window);
    }

    private sealed class Release(IWorkspaceWindow window) : IDisposable
    {
        public void Dispose()
        {
            lock (Windows) Windows.Remove(window);
            Interlocked.Increment(ref ended);
        }
    }
}
