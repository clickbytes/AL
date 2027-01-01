namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private PaletteLabels Labels => field ??= new(Workspace, tabs, screenNames, paneState, identities,
        Services.Titles, DisplayedPaneNames);
    private PalettePlaces Places => field ??= new(Seen, tools, Labels, () => OpenSessionWindows()
        .Select(w => new PaletteWindow(w.Seen, w.snapshotMap.WindowId, w.Labels, w.FocusWorkspace)).ToArray());
    private PalettePreview PalettePreview => field ??= new(Seen, Seen, Navigate, Services.Titles, Notices,
        ShowTerminalPreviewAsync);
    private CommandContextFactory CommandContexts => field ??= new(Scope, paneState, tools, Seen, controller,
        launchDefaults, Workspace, Labels, Actions);

    private CommandContext CommandContextNow() => CommandContexts.Create();
    private string PaletteSessionLabel() => Labels.Session();
    private string PalettePaneLabel(Guid screen, Guid pane) => Labels.Pane(screen, pane);
    private Task PreviewPaletteTerminalAsync(OverviewTarget target, Func<bool> current) =>
        PalettePreview.ShowAsync(target, current);
}
