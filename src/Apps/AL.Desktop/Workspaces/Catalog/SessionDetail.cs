using AL.Workspaces;

namespace AL.Desktop;

internal enum SessionPaneState
{
    Running,
    Ended,
    /// <summary>The terminal runs and no window shows it.</summary>
    InBackground,
    Empty,
    /// <summary>The session host cannot say.</summary>
    Unknown
}

/// <param name="Saved">The pane as a layout keeps it.</param>
/// <param name="Folder">Where the terminal works, when AL knows it.</param>
internal sealed record SessionPane(WorkspacePaneSnapshot Saved, string? Folder, SessionPaneState State)
{
    internal Guid Id => Saved.Id;
    internal string Profile => Saved.ProfileId;
    /// <summary>The name that a person gave the pane.</summary>
    internal string? Name => Saved.DisplayName;
    /// <summary>The terminal of the pane, when it has had one.</summary>
    internal WorkspaceSessionLink? Link => Saved.Session;
}

internal sealed record SessionScreen(string? Name, string? MarkerId, IReadOnlyList<SessionPane> Panes);

/// <param name="HasWindow">A window holds the session.</param>
/// <param name="HasScreens">A window shows screens of it, so its layout can be saved.</param>
internal sealed record SessionDetail(SessionSummary Summary, bool HasWindow, bool HasScreens,
    IReadOnlyList<SessionScreen> Screens)
{
    /// <summary>A pane window shows the session. It blocks a delete as a main window does.</summary>
    internal bool InPaneWindow { get; init; }
}

/// <summary>A session that a window holds now.</summary>
/// <param name="Tabs">Its screens as the windows show them. Null while they have nothing to say yet.</param>
internal sealed record OpenSession(string? Name, IReadOnlyList<WorkspaceTabSnapshot>? Tabs,
    IReadOnlySet<Guid> EndedPanes);
