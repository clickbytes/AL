using Avalonia.Controls;
using Avalonia.Threading;

namespace AL.Desktop;

// Wires the Home page to the window, and keeps Home shown while the window has no screen.
internal sealed partial class TerminalWindow
{
    private HomeView homeView = null!;
    private HomePresenter homePresenter = null!;
    private AgentStartButton homeAgent = null!;
    private (bool Connected, int Running) homeHost;
    private bool homeQueued;
    private bool withoutScreen;
    // Until a new window has its first screen, or knows that it gets none.
    private bool firstScreenPending;

    /// <summary>
    /// A window that runs itself shows Home while it has no screen. One that a check or a probe fills does not,
    /// unless it asks for it.
    /// </summary>
    internal bool ShowsHomeWithoutScreen { get; set; }

    private AgentStartButton BuildAgentStartButton(string name, Button button)
    {
        button.Name = name;
        return new(button, () => AgentAccounts.Shared.CommandProfiles().Count > 0, () =>
        {
            var menu = new ScreenOptionsMenu(new ThemeColors(terminal.ColorTheme), currentAppearance);
            BuildAccountMenu().Fill(menu.Items);
            return menu;
        }, AddAgentAccountAsync);
    }

    private void ShowAgentStartChoices()
    {
        homeAgent.Refresh();
        historyAgent.Refresh();
        firstHistoryAgent.Refresh();
    }

    private void ToggleAlHome()
    {
        // Without a screen there is no terminal to toggle to.
        if (tools.IsVisible && tools.CanReturnToTerminal()) tools.ReturnToTerminal();
        else _ = tools.OpenAsync(WorkspaceToolHost.HomePage);
    }

    private HomeView BuildHomePage()
    {
        homeAgent = BuildAgentStartButton("HomeStartAgent", WorkspaceButtonStyle.CreateOutline("", Text, ThemeBorder));
        homePresenter = new HomePresenter(SessionSummaryReader.Stored(), ReadLiveSessionsAsync,
            () => OpenSessionWindows().Where(window => window.tabs.Views.Count > 0)
                .Select(window => window.Workspace.Id).ToHashSet());
        homeView = new HomeView(
            new HomeActions(() => NewTabAsync(), OpenSessionCatalogAsync, NewConnectionAsync, OpenFromHomeAsync),
            homeAgent.Button, Text, Muted, Accent, ThemeBorder);
        HintShortcut(homeView.NewTerminal, "Open the default shell in a new screen", WorkspaceActionIds.NewScreen);
        tools.CanReturnToTerminal = () => tabs.Views.Count > 0;
        return homeView;
    }

    private async Task<SessionHostInventory?> ReadHomeInventoryAsync()
    {
        try
        {
            var host = await controller.ReadSessionHostInventoryAsync(CancellationToken.None);
            return host is not null && host.IsCurrent(controller) ? host : null;
        }
        // The saved sessions stay listed while the host cannot answer.
        catch (Exception e) when (RecoveryError(e) || e is TimeoutException or OperationCanceledException)
        {
            return null;
        }
    }

    private (bool Connected, int Running) HomeHost() =>
        (controller.Connected, controller.Connected ? controller.Sessions.Count(session => !session.Exited) : 0);

    private void ShowHomeModel()
    {
        homeHost = HomeHost();
        homeView.Show(homePresenter.Model(homeHost.Connected, homeHost.Running));
    }

    private async Task RefreshHomeAsync()
    {
        ShowHomeModel();
        using var reading = homeView.ReadingSessions();
        if (await homePresenter.ReadAsync() && !closing) ShowHomeModel();
    }

    private void RefreshHomeIfShown()
    {
        if (!closing && tools.Current == WorkspaceToolHost.HomePage) _ = RefreshHomeAsync();
    }

    private void ShowHomeLaunch()
    {
        var waiting = Phases.IsOpeningScreen || controller.Busy;
        homeView.ShowLaunch(!closing && CanLaunch, waiting ? null : LaunchBlocker,
            Phases.IsOpeningScreen ? "Opening screen…" : null);
    }

    // Runs after the current change, so that a screen which takes the place of another one is already there.
    private void QueueHome()
    {
        if (homeQueued) return;
        homeQueued = true;
        Dispatcher.UIThread.Post(() =>
        {
            homeQueued = false;
            SyncHome();
        });
    }

    // Without a screen Home is the window itself, so Explorer stays in reach: it leads to the terminals in background.
    private bool ToolPageHidesExplorer =>
        tools.IsVisible && !tools.IsOverlay && !(withoutScreen && tools.Current == WorkspaceToolHost.HomePage);

    // A window without a screen shows Home, and leaves it when its first screen arrives.
    private void SyncHome()
    {
        if (closing) return;
        if (tabs.Views.Count > 0)
        {
            if (withoutScreen && tools.Current == WorkspaceToolHost.HomePage) tools.ReturnToTerminal();
            withoutScreen = false;
        }
        else
        {
            withoutScreen = true;
            var opening = firstScreenPending || Phases.IsOpeningScreen || openingWorkspace || discoveringCli ||
                Phases.IsReceivingScreens || controller.Busy;
            if (ShowsHomeWithoutScreen && !opening && !tools.IsVisible && !palette.IsVisible && !alcPanel.IsVisible &&
                !AlDialogHost.For(this).IsOpen)
                tools.Open(WorkspaceToolHost.HomePage);
        }
        tools.RefreshReturn();
        if (tools.Current == WorkspaceToolHost.HomePage && homeHost != HomeHost()) RefreshHomeIfShown();
    }

    private async Task NewConnectionAsync()
    {
        if (!closing && await OpenConnectionsAsync() && connectionsView is not null) await connectionsView.AddAsync();
    }

    private async Task OpenFromHomeAsync(Guid id)
    {
        var result = await OpenCatalogEntryAsync(id);
        if (!closing && FindOpenWorkspace(id) is null) Notify(result, NoticeSeverity.Warning);
    }
}
