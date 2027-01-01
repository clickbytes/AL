using Avalonia.Media;

namespace AL.Desktop;

internal sealed class AppearanceUiBindings(TerminalWindow ui)
{
    private TerminalArchiveCommands ArchiveCommands => field ??= new(ui.InputUi.Scope, ui.Seen, ui.Workspace, ui.Dialogs,
        ui.statusBar.Activity, ui.Notices, archive => TerminalArchiveView.Show(ui, theming, ui.brushes, archive));
    internal Task ArchiveTerminalAsync() => ArchiveCommands.ArchiveTerminalAsync();
    internal Task ViewArchiveAsync() => ArchiveCommands.ViewArchiveAsync();
    internal Task DeleteArchiveAsync() => ArchiveCommands.DeleteArchiveAsync();

    private PrintedPaths Printed => field ??= new(ui.Seen, ui.paneState, ui.InputUi.Scope, ui.navigation, ui.tools, ui.Dialogs, ui.Notices,
        ui.FileTools.Locations, new(ui.FileTools.LocationAvailability, path => ui.FileTools.ReviewGitAsync(null, path), ui.FileTools.SendToAsync));

    internal static string? RemoteLocationBlocker(SessionController source) => PrintedPaths.RemoteLocationBlocker(source);

    internal TerminalPathActions CommandsForLocation(IPaneHandle pane, TerminalLocation location) =>
        Printed.CommandsForLocation(pane, location);
    internal Task FindLocationsAsync(TerminalView view) => Printed.FindLocationsAsync(view);

    internal Task UsePathAsync(TerminalLocation location, Func<TerminalLocation, bool, Task> run) =>
        Printed.UsePathAsync(location, run);
    internal readonly WindowTheme theming = new();
    internal ThemeSelection themeSelection => theming.Selection;
    internal DesktopPreferences appearancePreferences = DesktopPreferences.Default;
    internal ResolvedAppearance? currentAppearance => theming.Appearance;
    internal TerminalTheme committedTheme => theming.Committed;
    internal SolidColorBrush ThemeSelected => ui.brushes.Selected;
    internal SolidColorBrush ThemeBorder => ui.brushes.Border;
    internal SolidColorBrush ThemeBackground => ui.brushes.Background;
    internal SolidColorBrush ThemeAlert => ui.brushes.Alert;
    internal SolidColorBrush ThemeWarning => ui.brushes.Warning;
    internal TerminalTheme shownTheme => theming.Shown;
    public bool ReducedActivityEffects => theming.ReducedEffects;

    private ThemeApplication AppearanceUpdates => field ??= new(ui, theming, ui.brushes, ui.paneState, ui.PaneUi.noTerminal,
        ui.parts.Terminals.Cpu, ui.Seen, new(ui.palette, ui.alcPanel, ui.InputUi.RestoreAlcFocus),
        new(theme => ui.Programs.connectionsView?.ApplyTheme(theme), appearance =>
        {
            ui.AssistantUi.quickAsk?.ApplyAppearance(appearance);
            ui.FileTools.files.ApplyAppearance(appearance);
        }, ui.SetWindowTheme, ui.Landing.homeView.NewTerminal));

    private WindowThemePicker ThemePicker => field ??= new(ui, ui.Dialogs, ui.Seen, theming, ui.brushes, ApplyTheme, () =>
    {
        ui.Saving.MarkMainSnapshotDirty();
        ui.Options.RefreshSettingsView();
    });

    internal void InitTheme()
    {
        AppearanceUpdates.Initialize();
        ui.Options.LoadDesktopPreferences();
        ui.Options.FollowPreferences();
        ApplyTheme(committedTheme);
    }
    internal void ApplyTheme(TerminalTheme theme) => AppearanceUpdates.Apply(theme, appearancePreferences);
    internal void CommitTheme(TerminalTheme? own) => ThemePicker.CommitTheme(own);
    internal Task ChooseTheme() => ThemePicker.ChooseTheme();
}
