using Avalonia.Controls;

namespace AL.Desktop;

/// <summary>The names by which saved layouts and the window know the tools of the right dock.</summary>
internal static class DockToolIds
{
    internal const string Details = "details", Files = "files", Problems = "problems", Sessions = "sessions",
        Watch = "watch", Assistant = "assistant";
}

/// <summary>Where a tool goes when the dock splits in two groups.</summary>
internal enum DockPlace
{
    /// <summary>With the other tools, in the lower group.</summary>
    WithOthers,

    /// <summary>Alone in the upper group.</summary>
    Alone,

    /// <summary>In the lower group, as the one it shows first.</summary>
    Beside
}

/// <summary>A tool of the right dock. The dock shows the tools it is given and knows no single one.</summary>
internal interface IDockTool
{
    string Id { get; }
    string Title { get; }

    /// <summary>The icon of its tab; a tool without one shows its title.</summary>
    WorkspaceIcon? Icon { get; }

    Control View { get; }

    /// <summary>What the view shows changes on its own, so the window reads it again while it can be seen.</summary>
    bool NeedsRefresh { get; }

    void Refresh();

    /// <summary>The width that the dock takes when it first shows this tool and the person chose none.</summary>
    int? PreferredWidth { get; }

    DockPlace Place { get; }

    /// <summary>Stops what Escape stops before it leaves the dock. False leaves Escape to the dock.</summary>
    bool CancelPending();
}

/// <summary>A tool whose view and actions the window already has.</summary>
internal sealed record DockTool(string Id, string Title, Control View, WorkspaceIcon? Icon = null,
    Action? Reading = null) : IDockTool
{
    public Func<bool>? Cancelling { get; init; }
    public int? PreferredWidth { get; init; }
    public DockPlace Place { get; init; }
    public bool NeedsRefresh => Reading is not null;
    public void Refresh() => Reading?.Invoke();
    public bool CancelPending() => Cancelling?.Invoke() == true;
}

internal static class DockToolNames
{
    /// <summary>The ID as it appears in names of controls and commands: "details" is "Details".</summary>
    internal static string Name(this IDockTool tool) => string.Concat(tool.Id.Split('.', '-')
        .Where(part => part.Length > 0).Select(part => char.ToUpperInvariant(part[0]) + part[1..]));
}
