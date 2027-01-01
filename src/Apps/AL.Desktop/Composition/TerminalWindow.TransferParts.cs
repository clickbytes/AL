namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private HandoffPicker Handoffs => field ??= new(Seen, controller, Navigate, Context.Opener, Picker, Dialogs,
        Notices, tools, Services.Accounts, Services.SignIns,
        new(Seen, Seen, Dialogs, statusBar.Activity, Notices, InputScopes, tools, CaptureToolPane),
        new(PalettePaneLabel, () => ShowingFiles ? files.Context.Here : null, launch => StartAgentAsync(launch),
            text => ShowScratchpadAsync(text), FindLocalPane, id => SelectAsync(id)));

    private SessionNotes Notes => field ??= new(Workspace, Seen, Notices, Dialogs, Handoffs,
        () => ClientSize.Height, PaletteSessionLabel);

    private TaskReview Review => field ??= new(Workspace, Seen, paneState, Dialogs, tools, CaptureToolPane, Handoffs);

    private Task SendToAsync(Handoff content) => Handoffs.SendToAsync(content);
    private Task ShowScratchpadAsync(string? append = null) => Notes.ShowAsync(append);

    private ContextActions ContextTools => field ??= new(Seen, paneState, Picker, Dialogs, Notices, tools, parts.Tools.Ports,
        navigation, Seen, Seen, Notes, Handoffs, Review,
        new(RemoteLocationBlocker, ActivePaneHandle, CommandsForLocation, FindLocationsAsync),
        new(OpenVoiceAsync, ShowBasketAsync, RecentFoldersAsync, WatchTerminalAsync, CompareOutputAsync,
            ShowDiagnosticsAsync, SaveRecipeAsync, StartRecipeAsync));

    private IEnumerable<WorkspaceCommand> ProductivityActions() => ContextTools.ProductivityActions();
    private IEnumerable<WorkspaceCommand> MenuContext(IPaneHandle pane, LocationHit? hit) => ContextTools.MenuContext(pane, hit);
    private Task ShowContextAsync(TerminalView view) => ContextTools.ShowContextAsync(view);
    private Task ReviewGitAsync(string? commit, TerminalLocation? source = null) => ContextTools.ReviewGitAsync(commit, source);
}
