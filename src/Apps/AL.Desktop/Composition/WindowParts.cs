namespace AL.Desktop;

/// <summary>
/// The parts of one window, built by hand in the order in which they need each other. Each area has a file with its
/// own parts. They end in the reverse order when the window closes.
/// </summary>
internal sealed partial class WindowParts : IDisposable
{
    private readonly Stack<IDisposable> owned = [];

    internal WindowParts(WindowContext window)
    {
        Ports = BuildPorts(window);
    }

    /// <summary>Hands a part with an end of its own to the window.</summary>
    private T Own<T>(T part) where T : IDisposable
    {
        owned.Push(part);
        return part;
    }

    public void Dispose()
    {
        while (owned.TryPop(out var part)) part.Dispose();
    }
}
