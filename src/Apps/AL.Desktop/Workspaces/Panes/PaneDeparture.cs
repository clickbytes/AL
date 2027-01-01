using Avalonia.Controls;

namespace AL.Desktop;

/// <summary>What a pane does with its terminal before it leaves a screen or a window.</summary>
internal static class PaneDeparture
{
    /// <summary>
    /// The host notices a closed connection in its own time. A pane that types leaves its terminal before it goes, so
    /// that the list that is read next shows the terminal as free.
    /// </summary>
    internal static async Task ReleaseAsync(IEnumerable<Pane?> going)
    {
        foreach (var pane in going)
            if (pane is { Controller.CanWrite: true }) await pane.Controller.DetachAsync();
    }

    /// <summary>
    /// Gives up the terminal of the source pane once that pane is free. When it stays busy, the window that was opened
    /// for the move closes again, and false is returned.
    /// </summary>
    internal static async Task<bool> LeaveAsync(Pane source, Guid session, Pane destination, Action<string> refuse)
    {
        await LayoutSettle.WaitAsync(() => source.Controller.Busy);
        await source.Controller.DetachAsync(session);
        if (source.Controller.Current is null) return true;
        if (TopLevel.GetTopLevel(destination) is TerminalWindow other) await other.CloseForRestoreRollbackAsync();
        refuse("The pane is busy, so its terminal stays in this window.");
        return false;
    }
}
