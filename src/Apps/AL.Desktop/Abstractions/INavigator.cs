namespace AL.Desktop;

/// <summary>Takes the person to another place in the window.</summary>
internal interface INavigator
{
    /// <summary>Selects the pane that shows the terminal, in any window, or opens a screen for it.</summary>
    Task ShowTerminalAsync(Guid sessionId);

    /// <summary>Shows a screen of this window in place of a tool page.</summary>
    Task ShowScreenAsync(Guid? screen);

    /// <summary>Makes a pane of the visible screens the active one.</summary>
    void ActivatePane(Guid pane);

    /// <summary>Makes a pane of the visible screens the active one and gives it the keyboard.</summary>
    void FocusPane(Guid pane);

    /// <summary>Opens a tool page by its name, such as Settings.</summary>
    Task OpenPageAsync(string page);

    /// <summary>Closes a tool page, so that the terminals show.</summary>
    void LeavePage();

    /// <summary>Gives the keyboard back to what had it: the terminal, a tool page or the question about one.</summary>
    void RestoreFocus();

    /// <summary>Brings the window in front of the others.</summary>
    void BringForward();
}
