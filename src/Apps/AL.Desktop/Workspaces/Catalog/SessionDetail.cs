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

/// <param name="Name">The name that a person gave the pane.</param>
/// <param name="Folder">Where the terminal works, when AL knows it.</param>
/// <param name="Link">The terminal of the pane, when it has had one.</param>
internal sealed record SessionPane(Guid Id, string Profile, string? Name, string? Folder,
    WorkspaceSessionLink? Link, SessionPaneState State);

internal sealed record SessionScreen(string? Name, string? MarkerId, IReadOnlyList<SessionPane> Panes);

/// <param name="HasWindow">A window holds the session.</param>
/// <param name="HasScreens">A window shows screens of it, so its layout can be saved.</param>
internal sealed record SessionDetail(SessionSummary Summary, bool HasWindow, bool HasScreens,
    IReadOnlyList<SessionScreen> Screens);

/// <summary>A session that a window holds now.</summary>
/// <param name="Tabs">Its screens as the windows show them. Null while they have nothing to say yet.</param>
internal sealed record OpenSession(string? Name, IReadOnlyList<WorkspaceTabSnapshot>? Tabs,
    IReadOnlySet<Guid> EndedPanes);
