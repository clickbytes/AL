using Avalonia.Input;

namespace AL.Desktop;

/// <summary>
/// What this window does with every action of the catalog: it carries the action out, its terminals do, or it does
/// not have it.
/// </summary>
internal sealed partial class PaneWorkspaceWindow
{
    // False leaves the key to the program.
    private static readonly Dictionary<string, Func<PaneWorkspaceWindow, ShortcutAction, bool>> Carried = new()
    {
        [WorkspaceActionIds.PaneClose] = (window, action) =>
        {
            _ = window.RunAsync(window.ClosePaneAsync);
            return true;
        },
        [WorkspaceActionIds.PaneSplitRight] = (window, _) => window.StartBeside(WorkspaceAxis.Horizontal),
        [WorkspaceActionIds.PaneSplitDown] = (window, _) => window.StartBeside(WorkspaceAxis.Vertical),
        [WorkspaceActionIds.PaneFocus] = (window, action) => window.FocusToward(action),
        [WorkspaceActionIds.PaneCycle] = (window, action) => window.CyclePane(action.Variant == "previous"),
        [WorkspaceActionIds.PaneResize] = (window, action) => window.ResizeToward(action),
        [WorkspaceActionIds.ScrollBottom] = (window, _) =>
        {
            window.panes[window.layout.ActivePaneId].Terminal.ScrollToBottom();
            return true;
        },
        [WorkspaceActionIds.AgentNextWaiting] = (window, _) =>
        {
            window.GoToWaitingAgent();
            return true;
        }
    };

    internal static IReadOnlyCollection<string> CarriedActions => Carried.Keys;

    /// <summary>The terminal of a pane takes these keys itself.</summary>
    internal static IReadOnlySet<string> TerminalActions { get; } = new HashSet<string>
    {
        WorkspaceActionIds.TextSize, WorkspaceActionIds.Copy, WorkspaceActionIds.Paste, "terminal.scroll",
        WorkspaceActionIds.PreviousPrompt, WorkspaceActionIds.NextPrompt
    };

    /// <summary>This window has no search, palette, pages, screens, zoom or names.</summary>
    internal static IReadOnlySet<string> AbsentActions { get; } = new HashSet<string>
    {
        WorkspaceActionIds.Find, WorkspaceActionIds.CommandConsole, WorkspaceActionIds.CommandPalette,
        WorkspaceActionIds.Settings, WorkspaceActionIds.AgentHistory, WorkspaceActionIds.Files, WorkspaceActionIds.Home,
        WorkspaceActionIds.NewScreen, WorkspaceActionIds.NewSession, WorkspaceActionIds.ScreenSelect,
        WorkspaceActionIds.AskAssistant,
        WorkspaceActionIds.Explorer, WorkspaceActionIds.Details, WorkspaceActionIds.FocusDock, WorkspaceActionIds.SpeechToText,
        WorkspaceActionIds.FullScreen,
        WorkspaceActionIds.PaneZoom, WorkspaceActionIds.PaneEqualize, "tab.next", "tab.previous", "overlay.dismiss",
        "explorer.rename"
    };

    private void HandleShortcut(object? sender, KeyEventArgs e)
    {
        if (AlDialogHost.For(this).IsOpen ||
            WorkspaceShortcuts.TypesText(e.Key, e.KeyModifiers, KeyboardLayout.TypesWithAltGr)) return;
        var shortcuts = ShortcutSelection.From(inputPreferences);
        if (shortcuts.Match(e.Key, e.KeyModifiers) is { } action && Carried.TryGetValue(action.Id, out var carry))
            e.Handled = carry(this, action);
    }

    private bool StartBeside(WorkspaceAxis axis)
    {
        _ = RunAsync(() => CreateAndSplitAsync(axis));
        return true;
    }

    private bool CyclePane(bool previous)
    {
        if (VisiblePanes.Cycle(layout.Root, layout.ActivePaneId, previous) is not Guid id) return false;
        Activate(id);
        panes[id].FocusTerminal();
        return true;
    }

    private bool FocusToward(ShortcutAction action)
    {
        if (!Enum.TryParse<PaneDirection>(action.Variant, ignoreCase: true, out var direction) ||
            layout.DirectionalNeighbor(layout.ActivePaneId, direction) is not { } next) return false;
        Activate(next.PaneId);
        panes[next.PaneId].FocusTerminal();
        return true;
    }

    private bool ResizeToward(ShortcutAction action)
    {
        if (!Enum.TryParse<PaneDirection>(action.Variant, ignoreCase: true, out var direction) ||
            !layout.TryResizeToward(layout.ActivePaneId, direction, WorkspaceLayout.ResizeStep, out var resized))
            return false;
        layout = resized;
        RefreshLayout();
        return true;
    }
}
