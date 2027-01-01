using Avalonia.Controls;

namespace AL.Desktop;

/// <summary>
/// Where the window of a session is on the desktop. Several sessions can share one place, which shows one of them and
/// has a tab for each.
/// </summary>
internal interface IWindowPlace
{
    /// <summary>The sessions of this place, in the order of their tabs. The own one is among them.</summary>
    IReadOnlyList<IOpenWindow> Sessions { get; }

    /// <summary>Whether the person sees this session here, and not another one.</summary>
    bool IsShown { get; }

    /// <summary>The window that the person sees here.</summary>
    Window ShownWindow { get; }

    /// <summary>The person closes the place with all its sessions, not only the one that shows.</summary>
    bool ClosesAll { get; set; }

    /// <summary>Whether another session stays here when this one leaves.</summary>
    bool CanLeave { get; }

    /// <summary>Shows this session here, not minimized, and active.</summary>
    void BringForward();

    /// <summary>Gives the session a place of its own.</summary>
    void MoveToOwn();

    /// <summary>Closes the empty windows that the shown one has taken the place of. Nobody could return to them.</summary>
    void CloseReplaced();
}
