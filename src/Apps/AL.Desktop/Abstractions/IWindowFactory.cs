namespace AL.Desktop;

/// <summary>What a new window begins with.</summary>
/// <param name="Workspace">The user session that it belongs to.</param>
internal sealed record WindowRequest(WorkspaceContext Workspace)
{
    /// <summary>It starts with the host and a first screen, as the window of a new session does. Otherwise it waits
    /// for the screens or panes that its creator brings.</summary>
    internal bool OpensFirstScreen { get; init; }

    /// <summary>The folder of the first screen.</summary>
    internal string? Folder { get; init; }
}

/// <summary>Makes windows for code that is not one.</summary>
internal interface IWindowFactory
{
    /// <summary>Starts the host at Home without opening a shell.</summary>
    INewWindow CreateHome();

    /// <summary>A window that does not show yet.</summary>
    INewWindow Create(WindowRequest request);
}

/// <summary>A window in the hands of its creator.</summary>
internal interface INewWindow : IOpenWindow
{
    void Show();

    /// <summary>Shows it in the place of another window, as its next session. Alone without one.</summary>
    /// <param name="keepsPosition">It opens where its saved layout says, and not where the other one is.</param>
    void ShowBeside(IOpenWindow? neighbour, bool keepsPosition = false);

    /// <summary>Closes it after a failure. Its terminals keep running and nothing is asked or saved.</summary>
    Task DiscardAsync();
}
