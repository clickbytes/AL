namespace AL.Desktop;

/// <summary>
/// One place on the desktop that holds the windows of several sessions and shows one of them. It decides which one;
/// the caller exchanges them on the desktop.
/// </summary>
internal sealed class SessionFrame<TWindow> where TWindow : class
{
    private readonly List<TWindow> members;
    // The one shown last is at the end.
    private readonly List<TWindow> used;

    internal SessionFrame(TWindow first)
    {
        members = [first];
        used = [first];
    }

    /// <summary>In the order in which they were added, which is the order of the session tabs.</summary>
    internal IReadOnlyList<TWindow> Members => members;

    internal TWindow? Shown => used.Count > 0 ? used[^1] : null;

    /// <summary>Shows a window, which joins when it is new here. Returns the one that it replaces, if any.</summary>
    internal TWindow? Show(TWindow window)
    {
        var replaced = Shown;
        if (!members.Contains(window)) members.Add(window);
        used.Remove(window);
        used.Add(window);
        return ReferenceEquals(replaced, window) ? null : replaced;
    }

    /// <summary>Takes a window out. Returns the one to show instead when it was the shown one: the one used before it.</summary>
    internal TWindow? Remove(TWindow window)
    {
        var shown = ReferenceEquals(Shown, window);
        members.Remove(window);
        used.Remove(window);
        return shown ? Shown : null;
    }
}
