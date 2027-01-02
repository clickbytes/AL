using AL.Commands;
using Avalonia.Controls;
using Avalonia.Input;

namespace AL.Desktop;

internal sealed class InputUiBindings(TerminalWindow ui)
{
    internal void ToggleOverview()
    {
        if (ui.Landing.ToolPageHidesExplorer) return;
        ui.Toolbar.sides.WantExplorer(!ui.Toolbar.sidebar.IsVisible);
        ui.Toolbar.reflowSides();
        if (ui.Toolbar.sidebar.IsVisible) ui.Explorer.FocusSessionOverview();
        else if (!ui.alcPanel.IsVisible) ui.RestoreWorkspaceFocus();
    }

    internal void ToggleFullScreen()
    {
        ui.place.ToggleFullScreen();
        if (!ui.alcPanel.IsVisible && !ui.tools.IsVisible) ui.PaneUi.ActiveTerminal.Focus();
    }
    internal WorkspaceCloseTarget CloseTarget => new(ui.tools.Current, ui.PaneUi.displayedTab);

    internal void WorkspaceKeyDown(object? sender, KeyEventArgs e) =>
        _ = UiCommand.RunAsync(() => Keys.HandleAsync(e), "Handle window shortcut");
    internal CommandScope Scope => ui.parts.Commands.Scope;
    internal ShortcutBindings Shortcuts => ui.parts.Commands.Shortcuts;
    internal ShortcutSelection bindings => Shortcuts.Selection;
    internal KeyChord? paletteShortcut => Shortcuts.PaletteShortcut;
    internal string PaletteShortcutText => Shortcuts.PaletteShortcutText;

    internal Func<Key, bool, bool> TypesWithAltGr
    {
        get => Shortcuts.TypesWithAltGr;
        set => Shortcuts.TypesWithAltGr = value;
    }

    internal void HintShortcut(Control control, string label, string action) =>
        Shortcuts.HintShortcut(control, label, action);

    private WorkspaceKeyRouter Keys => field ??= new(Shortcuts,
        new PaneShortcuts(Shortcuts, ui.tools, ui.paneState, ui.Seen, ui.Navigate, ui.Seen, () => ui.search.IsVisible,
            () => ui.PaneUi.VisiblePaneTree, ui.PaneUi.paneZoom.IsZoomed, ui.ScreenUi.ShowPaneLayout,
            () => ui.AssistantUi.TranscribeAsync(startImmediately: true, fromShortcut: true), ui.CatalogUi.CommandDispatch.TryRunAsync,
            id => CommandFeatures.IsEnabled(id, ui.settings.Current.Features)),
        ui.tools, ui.Toolbar.sides, ui.search, ui.alcPanel, ui.palette, ui.Dialogs, ui.Seen,
        new(() => ui.Options.settingsView?.IsRecordingShortcut == true, ui.AssistantUi.HandleAssistantInput, page => page switch
        {
            FileBrowser.Name => ui.FileTools.files.TryDismiss(),
            "Settings" => ui.Options.settingsView?.TryClearSearch() == true,
            "Sessions" => ui.SessionsUi.catalogView.TryCancelRename(),
            TerminalWindow.AgentHistoryPage => ui.Agents.agentHistory.TryClearSearch(),
            _ => false
        }, ui.Landing.ToggleAlHome, ui.PaneUi.CancelPaneDrag, () => CloseTarget, ui.Panels.EscapeDock, ToggleOverview, OpenAlc, ui.ScreenUi.CycleViewAsync,
            () => ui.FileTools.ShowingFiles ? ui.FileTools.CommandsForFiles().Concat(ui.CatalogUi.Commands()) : ui.CatalogUi.Commands()));

    internal void TogglePalette() => Keys.TogglePalette();
    internal bool CommandsAvailable => Scope.Available;
    internal string? LaunchBlocker => Scope.LaunchBlocker;
    internal bool CanLaunch => LaunchBlocker is null;
    internal bool CanCreateWorkspace => !ui.closing && !ui.SessionsUi.openingWorkspace;
    internal CommandTarget CaptureCommandTarget(Guid? view) => Scope.Capture(view);
    internal string? CommandBlocker(CommandTarget target) => Scope.Blocker(target);
    internal Func<bool> CapturePaletteTarget(Guid? view) => Scope.CapturePaletteTarget(view);
    internal Guid? ActiveViewId => Scope.View;

    internal WorkspaceActions Actions => field ??= new(Scope, ui.paneState, ui.Seen, ui.controller, ui.Programs.launchDefaults,
        ui.Notices, ui.Monitoring.ShowResourcesAsync, () => ui.ScreenUi.NewTabAsync(), ui.ClosingScreens.MoveActivePaneToBackgroundAsync, ui.ClosingScreens.EndActiveTerminalAsync);

    internal Task<CommandOutcome> RunWorkspaceActionAsync(string id, Guid? view) => Actions.RunAsync(id, view);

    private AlcConsole ConsolePrompt => field ??= new(Scope, ui.alcPanel, ui.palette, ui.search, ui.Dialogs, ui.Navigate, ui.Seen,
        ui.AppearanceUi.theming, Actions, new(ui.parts.Commands.TextSize.Set, ui.AppearanceUi.CommitTheme, ui.Monitoring.RequireLiveCpuWithinBudgetAsync,
            ui.Monitoring.ReloadResources, id => ui.CatalogUi.CommandDispatch.ListedRefusal(id)));
    internal void OpenAlc() => ConsolePrompt.Open(() => ui.FocusManager?.GetFocusedElement(), () => ui.heading.Text);
    internal void RestoreAlcFocus() => ConsolePrompt.RestoreFocus();
    internal void RefreshAlcScope() => ConsolePrompt.RefreshScope();
    internal ContributedCommands Contributed => ConsolePrompt.Contributed;

    // Call on the UI thread with all current profiles, at startup and after every profile change.
    internal void PublishAgentCommands(IReadOnlyList<AgentCommandProfile> profiles,
        Func<AgentCommandProfile, Task<CommandOutcome>> start, Func<AgentCommandProfile, Task<CommandOutcome>> shell,
        Func<AgentCommandProfile, WorkspaceAxis, Task<CommandOutcome>> split) =>
        AgentCommandSource.Publish(Contributed, profiles, start, shell, split);

    internal void ShowCommandResult(CommandOutcome outcome)
    {
        if (!outcome.Said) ui.Notify(outcome.Message, outcome.Severity);
    }

    internal void ApplyPaneTextSizeAction(Guid paneId, TerminalTextSizeAction action) =>
        ui.parts.Commands.TextSize.Apply(paneId, action);

    private PaletteLabels Labels => field ??= new(ui.Workspace, ui.Toolbar.tabs, ui.screenNames, ui.paneState, ui.PaneUi.identities,
        ui.Services.Titles, ui.PaneUi.DisplayedPaneNames);

    internal PalettePlaces Places => field ??= new(ui.Seen, ui.tools, Labels, () => ui.TabBar.OpenSessionWindows()
        .Select(w => new PaletteWindow(w.Seen, w.Saving.snapshotMap.WindowId, w.InputUi.Labels, w.SessionsUi.FocusWorkspace)).ToArray());

    private PalettePreview PalettePreview => field ??= new(ui.Seen, ui.Seen, ui.Navigate, ui.Services.Titles, ui.Notices,
        ui.Explorer.ShowTerminalPreviewAsync);

    private CommandContextFactory CommandContexts => field ??= new(Scope, ui.paneState, ui.tools, ui.Seen, ui.controller,
        ui.Programs.launchDefaults, ui.Workspace, Labels, Actions);
    internal CommandContext CommandContextNow() => CommandContexts.Create();
    internal string PaletteSessionLabel() => Labels.Session();
    internal string PalettePaneLabel(Guid screen, Guid pane) => Labels.Pane(screen, pane);

    internal Task PreviewPaletteTerminalAsync(OverviewTarget target, Func<bool> current) =>
        PalettePreview.ShowAsync(target, current);
}
