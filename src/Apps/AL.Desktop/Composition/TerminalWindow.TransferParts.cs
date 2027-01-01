namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private HandoffPicker Handoffs => field ??= new(Seen, paneState, controller, Seen, Seen, Picker, Dialogs,
        Notices, tools, Services.Accounts, Services.SignIns,
        new(Seen, Seen, Dialogs, statusBar.Activity, Notices, InputScopes, tools, CaptureToolPane),
        new(PalettePaneLabel, () => ShowingFiles ? files.Context.Here : null, launch => StartAgentAsync(launch),
            text => ShowScratchpadAsync(text)));

    private SessionNotes Notes => field ??= new(Workspace, Seen, Notices, Dialogs, Handoffs,
        () => ClientSize.Height, PaletteSessionLabel);

    private TaskReview Review => field ??= new(Workspace, Seen, paneState, Dialogs, tools, CaptureToolPane, Handoffs);

    private Task SendToAsync(Handoff content) => Handoffs.SendToAsync(content);
    private Task ShowScratchpadAsync(string? append = null) => Notes.ShowAsync(append);

    private ContextActions Actions => field ??= new(Seen, paneState, Picker, Dialogs, Notices, tools, parts.Tools.Ports,
        navigation, Seen, Seen, Notes, Handoffs, Review,
        new(RemoteLocationBlocker, ActivePaneHandle, CommandsForLocation, FindLocationsAsync),
        new(OpenVoiceAsync, ShowBasketAsync, RecentFoldersAsync, WatchTerminalAsync, CompareOutputAsync,
            ShowDiagnosticsAsync, SaveRecipeAsync, StartRecipeAsync));

    private IEnumerable<WorkspaceCommand> ProductivityActions() => Actions.ProductivityActions();
    private IEnumerable<WorkspaceCommand> MenuContext(IPaneHandle pane, LocationHit? hit) => Actions.MenuContext(pane, hit);
    private Task ShowContextAsync(TerminalView view) => Actions.ShowContextAsync(view);
    private Task ReviewGitAsync(string? commit, TerminalLocation? source = null) => Actions.ReviewGitAsync(commit, source);

    private async Task JumpToTerminalAsync(Guid id)
    {
        foreach (var (screen, layout) in layouts)
        {
            if (layout.Panes.FirstOrDefault(x => x.SessionId == id) is not { } pane) continue;
            if (displayedTab != screen) await SelectViewAsync(screen);
            if (displayedTab == screen && ActiveLayout?.Panes.Any(x => x.PaneId == pane.PaneId && x.SessionId == id) == true)
                FocusPane(pane.PaneId);
            return;
        }
        await SelectAsync(id);
    }
}
