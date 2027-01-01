using AL.Session.Contracts;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private (int Columns, int Rows) StartingGrid => ActivePane is { } shown ? PaneStart.GridOf(shown.Terminal)
        : PaneStart.GridOfOnlyPane(workspaceSurface.Bounds.Size, noTerminal, settings);

    private Task<SessionInfo?> OpenScreenAsync(PaneStart start, Action<Pane>? installed = null,
        Action<string>? notStarted = null)
    {
        tools.ReturnToTerminal();
        return new ScreenOpening(new(NewPaneController, PreparePane, ConfigurePaneMenu, ReportFromTerminal, Refuse,
            () => closing, RefreshScreenLaunchFeedback, ShowOpenedScreen, FocusOpenedScreen, ShowPaneEnd),
            Phases, controller, paneState, tabs).OpenAsync(start, installed, notStarted);
    }

    private void ShowOpenedScreen(Guid screen, Pane pane)
    {
        pane.Controller.Changed += RefreshActivePane;
        TrySelectScreen(screen);
    }

    private void FocusOpenedScreen(Guid screen)
    {
        if (!closing && displayedTab == screen && !alcPanel.IsVisible && !tools.IsVisible) ActiveTerminal.Focus();
    }
}
