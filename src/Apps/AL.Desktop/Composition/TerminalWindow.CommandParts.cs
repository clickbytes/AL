using AL.Commands;
using Avalonia.Controls;
using Avalonia.Input;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private void ToggleOverview()
    {
        if (ToolPageHidesExplorer) return;
        sides.WantExplorer(!sidebar.IsVisible);
        reflowSides();
        if (sidebar.IsVisible) FocusSessionOverview();
        else if (!alcPanel.IsVisible) RestoreWorkspaceFocus();
    }

    private void ToggleFullScreen()
    {
        place.ToggleFullScreen();
        if (!alcPanel.IsVisible && !tools.IsVisible) ActiveTerminal.Focus();
    }

    private WorkspaceCloseTarget CloseTarget => new(tools.Current, displayedTab);

    private void WorkspaceKeyDown(object? sender, KeyEventArgs e) =>
        _ = UiCommand.RunAsync(() => Keys.HandleAsync(e), "Handle window shortcut");

    private CommandScope Scope => parts.Commands.Scope;
    private ShortcutBindings Shortcuts => parts.Commands.Shortcuts;
    private ShortcutSelection bindings => Shortcuts.Selection;
    private KeyChord? paletteShortcut => Shortcuts.PaletteShortcut;
    private string PaletteShortcutText => Shortcuts.PaletteShortcutText;
    internal Func<Key, bool, bool> TypesWithAltGr
    {
        get => Shortcuts.TypesWithAltGr;
        set => Shortcuts.TypesWithAltGr = value;
    }

    private void HintShortcut(Control control, string label, string action) =>
        Shortcuts.HintShortcut(control, label, action);

    private WorkspaceKeyRouter Keys => field ??= new(Shortcuts,
        new PaneShortcuts(Shortcuts, tools, paneState, Seen, Navigate, Seen, () => search.IsVisible,
            () => VisiblePaneTree, paneZoom.IsZoomed, ShowPaneLayout,
            () => TranscribeAsync(startImmediately: true, fromShortcut: true), CommandDispatch.TryRunAsync),
        tools, sides, search, alcPanel, palette, Dialogs, Seen,
        new(() => settingsView?.IsRecordingShortcut == true, HandleAssistantInput, page => page switch
        {
            "Settings" => settingsView?.TryClearSearch() == true,
            "Sessions" => catalogView.TryCancelRename(),
            AgentHistoryPage => agentHistory.TryClearSearch(),
            _ => false
        }, ToggleAlHome, CancelPaneDrag, () => CloseTarget, EscapeDock, ToggleOverview, OpenAlc, CycleViewAsync,
            () => ShowingFiles ? CommandsForFiles().Concat(Commands()) : Commands()));

    private void TogglePalette() => Keys.TogglePalette();

    private bool CommandsAvailable => Scope.Available;
    private string? LaunchBlocker => Scope.LaunchBlocker;
    internal bool CanLaunch => LaunchBlocker is null;
    private bool CanCreateWorkspace => !closing && !openingWorkspace;
    private CommandTarget CaptureCommandTarget(Guid? view) => Scope.Capture(view);
    private string? CommandBlocker(CommandTarget target) => Scope.Blocker(target);
    private Func<bool> CapturePaletteTarget(Guid? view) => Scope.CapturePaletteTarget(view);
    private Guid? ActiveViewId => Scope.View;

    private WorkspaceActions Actions => field ??= new(Scope, paneState, Seen, controller, launchDefaults,
        Notices, ShowResourcesAsync, () => NewTabAsync(), MoveActivePaneToBackgroundAsync, EndActiveTerminalAsync);
    private Task<CommandOutcome> RunWorkspaceActionAsync(string id, Guid? view) => Actions.RunAsync(id, view);

    private readonly CommandsPanel alcPanel = new();
    private AlcConsole ConsolePrompt => field ??= new(Scope, alcPanel, palette, search, Dialogs, Navigate, Seen,
        theming, Actions, new(parts.Commands.TextSize.Set, CommitTheme, RequireLiveCpuWithinBudgetAsync,
            ReloadResources, id => CommandDispatch.ListedRefusal(id)));

    private void OpenAlc() => ConsolePrompt.Open(() => FocusManager?.GetFocusedElement(), () => heading.Text);
    private void RestoreAlcFocus() => ConsolePrompt.RestoreFocus();
    private void RefreshAlcScope() => ConsolePrompt.RefreshScope();
    private ContributedCommands Contributed => ConsolePrompt.Contributed;

    // Call on the UI thread with all current profiles, at startup and after every profile change.
    internal void PublishAgentCommands(IReadOnlyList<AgentCommandProfile> profiles,
        Func<AgentCommandProfile, Task<CommandOutcome>> start, Func<AgentCommandProfile, Task<CommandOutcome>> shell,
        Func<AgentCommandProfile, WorkspaceAxis, Task<CommandOutcome>> split) =>
        AgentCommandSource.Publish(Contributed, profiles, start, shell, split);

    private void ShowCommandResult(CommandOutcome outcome)
    {
        if (!outcome.Said) Notify(outcome.Message, outcome.Severity);
    }

    internal void ApplyPaneTextSizeAction(Guid paneId, TerminalTextSizeAction action) =>
        parts.Commands.TextSize.Apply(paneId, action);
}
