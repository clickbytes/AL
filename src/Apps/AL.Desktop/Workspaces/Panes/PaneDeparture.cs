using Avalonia.Controls;

namespace AL.Desktop;

/// <summary>The side that a pane leaves when it moves to another window.</summary>
internal static class PaneDeparture
{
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
