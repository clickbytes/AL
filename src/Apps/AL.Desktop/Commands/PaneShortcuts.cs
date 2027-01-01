using Avalonia.Input;

namespace AL.Desktop;

internal sealed class PaneShortcuts(
    ShortcutBindings shortcuts,
    WorkspaceToolHost tools,
    IPanes panes,
    IActivePane active,
    INavigator navigator,
    ICommandRunner commands,
    Func<bool> searchOpen,
    Func<WorkspaceNode?> visibleTree,
    Func<Guid, Guid, bool> zoomed,
    Action<WorkspaceLayout> resize,
    Func<Task> transcribe,
    Func<string, string?, Task<bool>> run, Func<string, bool>? enabled = null)
{
    // False leaves the key to the program. Nothing is awaited before it.
    internal async Task<bool> TryAsync(KeyEventArgs e)
    {
        if (searchOpen() || !WorkspaceShortcuts.TryPaneAction(shortcuts.Selection, e.Key, e.KeyModifiers,
            out var action)) return false;
        if (enabled is not null && !enabled(action.Id)) return false;
        // Page shortcuts also work from another page.
        if (tools.IsVisible && action.Id is not (WorkspaceActionIds.AgentHistory or WorkspaceActionIds.Files or
            WorkspaceActionIds.AskAssistant)) return false;
        if (action.Id == WorkspaceActionIds.Files && tools.Current == "Files")
        {
            tools.Leave();
            return true;
        }
        if (action.Id is WorkspaceActionIds.PaneFocus or WorkspaceActionIds.PaneCycle or WorkspaceActionIds.PaneResize)
            return TryPaneNavigation(action);
        if (action.Id == WorkspaceActionIds.ScrollBottom)
        {
            active.Terminal.ScrollToBottom();
            return true;
        }
        if (!commands.Available) return false;
        if (action.Id == WorkspaceActionIds.SpeechToText)
        {
            await transcribe();
            return true;
        }
        return await run(action.Id, action.Variant);
    }

    // Without a pane or a split in that direction the arrows belong to the program.
    private bool TryPaneNavigation(ShortcutAction action)
    {
        if (!commands.Available || panes.ActiveLayout is not { } layout || panes.DisplayedScreen is not Guid screen) return false;
        if (action.Id == WorkspaceActionIds.PaneCycle)
        {
            if (visibleTree() is not { } root ||
                VisiblePanes.Cycle(root, layout.ActivePaneId, action.Variant == "previous") is not Guid id) return false;
            navigator.FocusPane(id);
            return true;
        }
        if (!Enum.TryParse<PaneDirection>(action.Variant, ignoreCase: true, out var direction)) return false;
        if (action.Id == WorkspaceActionIds.PaneFocus)
        {
            if (visibleTree() is not { } root ||
                PaneGeometry.FindNeighbor(root, layout.ActivePaneId, direction) is not { } next) return false;
            navigator.FocusPane(next.PaneId);
            return true;
        }
        if (zoomed(screen, layout.ActivePaneId) ||
            !layout.TryResizeToward(layout.ActivePaneId, direction, WorkspaceLayout.ResizeStep, out var resized)) return false;
        resize(resized);
        return true;
    }
}
