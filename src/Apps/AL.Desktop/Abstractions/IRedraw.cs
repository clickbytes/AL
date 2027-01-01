namespace AL.Desktop;

/// <summary>Draws again what shows something that changed elsewhere. A part that only changes itself does not ask.</summary>
internal interface IRedraw
{
    /// <summary>Everything that follows the host, the panes and the input target of this window.</summary>
    void Window();

    /// <summary>The same after a change of screens or panes that the host did not see. They are laid out again.</summary>
    void Layout();

    /// <summary>The session tabs, the overview and Home in every window.</summary>
    void Sessions();

    /// <summary>The names, counts and marks on the screen tabs of this window.</summary>
    void ScreenTabs();

    /// <summary>The tree of sessions and screens of this window.</summary>
    void Overview();
}
