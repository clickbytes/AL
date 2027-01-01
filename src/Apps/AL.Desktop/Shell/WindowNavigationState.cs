using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>The screens of a window, the one that the person chose, and whether they have to be drawn again.</summary>
internal sealed class WindowNavigationState
{
    private IReadOnlyList<SessionInfo>? inventory;
    private bool hadConnection;
    internal WorkspaceTabs Tabs { get; } = new();
    internal Guid? SelectedScreen { get; set; }
    internal long Revision { get; private set; }

    internal void ViewChanged() => Revision++;

    internal void Invalidate() => inventory = null;

    /// <summary>False while neither the host's list nor the connection changed since the last draw.</summary>
    internal bool Update(IReadOnlyList<SessionInfo> sessions, bool connected)
    {
        if (hadConnection == connected && ReferenceEquals(inventory, sessions)) return false;
        hadConnection = connected;
        inventory = sessions;
        return true;
    }
}
