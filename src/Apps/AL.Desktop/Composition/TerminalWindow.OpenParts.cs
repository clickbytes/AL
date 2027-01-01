using AL.Session.Contracts;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private (int Columns, int Rows) StartingGrid => ActivePane is { } shown ? PaneStart.GridOf(shown.Terminal)
        : PaneStart.GridOfOnlyPane(workspaceSurface.Bounds.Size, noTerminal, settings);

    private IScreenOpener CreateScreenOpener()
    {
        var surface = new ScreenOpeningWindow(NewPaneController, PreparePane, ConfigurePaneMenu, ReportFromTerminal,
            Refuse, () => closing, RefreshScreenLaunchFeedback, ShowOpenedScreen, FocusOpenedScreen, ShowPaneEnd);
        return new ScreenOpener(controller, Phases, launchDefaults, () => Shells, () => LaunchBlocker,
            () => StartingGrid, tools.ReturnToTerminal, surface.Refuse, new(surface, Phases, controller, paneState, tabs));
    }

    internal Task<SessionInfo?> NewScreenAsync(string? shell, string? folder) =>
        Context.Opener.OpenShellAsync(shell, folder);

    private Task<SessionInfo?> OpenScreenAsync(PaneStart start, Action<Pane>? installed = null,
        Action<string>? notStarted = null) => Context.Opener.OpenAsync(start, installed, notStarted);

    private void ShowOpenedScreen(Guid screen, Pane pane)
    {
        pane.StateChanged += RefreshActivePane;
        TrySelectScreen(screen);
    }

    private void FocusOpenedScreen(Guid screen)
    {
        if (!closing && displayedTab == screen && !alcPanel.IsVisible && !tools.IsVisible) ActiveTerminal.Focus();
    }
}
