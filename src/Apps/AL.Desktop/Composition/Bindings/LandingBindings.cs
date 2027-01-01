using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia;

namespace AL.Desktop;

internal sealed class LandingBindings(TerminalWindow ui)
{
    internal HomeView homeView = null!;
    private HomePresenter homePresenter = null!;
    private AgentStartButton homeAgent = null!;
    private (bool Connected, int Running) homeHost;
    private bool homeQueued;
    private bool withoutScreen;

    internal AgentStartButton BuildAgentStartButton(string name, Button button)
    {
        button.Name = name;
        return new(button, () => ui.Services.Accounts.CommandProfiles().Count > 0, () =>
        {
            var menu = new ScreenOptionsMenu(new ThemeColors(ui.AppearanceUi.shownTheme), ui.AppearanceUi.currentAppearance);
            ui.Agents.BuildAccountMenu().Fill(menu.Items);
            return menu;
        }, ui.Agents.AddAgentAccountAsync);
    }

    internal void ShowAgentStartChoices()
    {
        homeAgent.Refresh();
        ui.Agents.historyAgent.Refresh();
        ui.Agents.firstHistoryAgent.Refresh();
    }

    internal void ToggleAlHome()
    {
        // Without a screen there is no terminal to toggle to.
        if (ui.tools.IsVisible && ui.tools.CanReturnToTerminal()) ui.tools.ReturnToTerminal();
        else _ = ui.tools.OpenAsync(WorkspaceToolHost.HomePage);
    }

    internal HomeView BuildHomePage()
    {
        homeAgent = BuildAgentStartButton("HomeStartAgent", WorkspaceButtonStyle.CreateOutline("", ui.Text, ui.AppearanceUi.ThemeBorder));
        homePresenter = new HomePresenter(SessionSummaryReader.Stored(), ui.SessionsUi.ReadLiveSessionsAsync,
            () => ui.TabBar.OpenSessionWindows().Where(window => window.Toolbar.tabs.Views.Count > 0)
                .Select(window => window.Workspace.Id).ToHashSet());
        homeView = new HomeView(
            new HomeActions(() => ui.ScreenUi.NewTabAsync(), ui.SessionsUi.OpenSessionCatalogAsync, NewConnectionAsync,
                OpenFromHomeAsync, ui.Options.OpenSettingsTargetAsync),
            homeAgent.Button, ui.Text, ui.Muted, ui.Accent, ui.AppearanceUi.ThemeBorder);
        ui.InputUi.HintShortcut(homeView.NewTerminal, "Open the default shell in a new screen", WorkspaceActionIds.NewScreen);
        ui.tools.CanReturnToTerminal = () => ui.Toolbar.tabs.Views.Count > 0;
        return homeView;
    }

    internal async Task<SessionHostInventory?> ReadHomeInventoryAsync()
    {
        try
        {
            var host = await ui.controller.ReadSessionHostInventoryAsync(CancellationToken.None);
            return host is not null && host.IsCurrent(ui.controller) ? host : null;
        }
        // The saved sessions stay listed while the host cannot answer.
        catch (Exception e) when (SessionsUiBindings.RecoveryError(e) || e is TimeoutException or OperationCanceledException)
        {
            return null;
        }
    }

    private (bool Connected, int Running) HomeHost() =>
        (ui.controller.Connected, ui.controller.Connected ? ui.controller.Sessions.Count(session => !session.Exited) : 0);

    private void ShowHomeModel()
    {
        homeHost = HomeHost();
        homeView.Show(homePresenter.Model(homeHost.Connected, homeHost.Running));
    }

    internal async Task RefreshHomeAsync()
    {
        ShowHomeModel();
        using var reading = homeView.ReadingSessions();
        if (await homePresenter.ReadAsync() && !ui.closing) ShowHomeModel();
    }

    internal void RefreshHomeIfShown()
    {
        if (!ui.closing && ui.tools.Current == WorkspaceToolHost.HomePage) _ = RefreshHomeAsync();
    }

    internal void ShowHomeLaunch()
    {
        var waiting = ui.Phases.IsOpeningScreen || ui.controller.Busy;
        homeView.ShowLaunch(!ui.closing && ui.InputUi.CanLaunch, waiting ? null : ui.InputUi.LaunchBlocker,
            ui.Phases.IsOpeningScreen ? "Opening screen…" : null);
    }

    // Runs after the current change, so that a screen which takes the place of another one is already there.
    internal void QueueHome()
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
    internal bool ToolPageHidesExplorer =>
        ui.tools.IsVisible && !ui.tools.IsOverlay && !(withoutScreen && ui.tools.Current == WorkspaceToolHost.HomePage);

    // A window without a screen shows Home, and leaves it when its first screen arrives.
    private void SyncHome()
    {
        if (ui.closing) return;
        if (ui.Toolbar.tabs.Views.Count > 0)
        {
            if (withoutScreen && ui.tools.Current == WorkspaceToolHost.HomePage) ui.tools.ReturnToTerminal();
            withoutScreen = false;
        }
        else
        {
            withoutScreen = true;
            var opening = ui.firstScreenPending || ui.Phases.IsOpeningScreen || ui.SessionsUi.openingWorkspace || ui.Programs.discoveringCli ||
                ui.Phases.IsReceivingScreens || ui.controller.Busy;
            if (ui.ShowsHomeWithoutScreen && !opening && !ui.tools.IsVisible && !ui.palette.IsVisible && !ui.alcPanel.IsVisible &&
                !ui.Dialogs.IsOpen)
                ui.tools.Open(WorkspaceToolHost.HomePage);
        }
        ui.tools.RefreshReturn();
        if (ui.tools.Current == WorkspaceToolHost.HomePage && homeHost != HomeHost()) RefreshHomeIfShown();
    }

    private async Task NewConnectionAsync()
    {
        if (!ui.closing && await ui.Programs.OpenConnectionsAsync() && ui.Programs.connectionsView is not null) await ui.Programs.connectionsView.AddAsync();
    }

    internal async Task OpenFromHomeAsync(Guid id)
    {
        var result = await ui.SessionsUi.OpenCatalogEntryAsync(id);
        if (!ui.closing && ui.SessionsUi.FindOpenWorkspace(id) is null) ui.Notify(result, NoticeSeverity.Warning);
    }
    internal Guid? startupRecoveryWorkspace;

    internal async Task ResumeLastAsync()
    {
        bool Canceled() => ui.closing || !ui.IsVisible || ui.Toolbar.tabs.Views.Count != 0 || ui.Phases.IsRearranging || ui.tools.Current is not (null or WorkspaceToolHost.HomePage) ||
            ui.palette.IsVisible || ui.alcPanel.IsVisible || ui.search.IsVisible || ui.Dialogs.IsOpen;
        if (ui.SessionsUi.openingWorkspace || Canceled()) return;
        try
        {
            using var checking = ui.statusBar.Activity.Begin("Checking last session…");
            var decision = await Task.Run(() => WorkspaceStartup.Resolve(TerminalWindow.StartupEnabled));
            if (decision.WorkspaceId is not Guid id || ui.SessionsUi.openingWorkspace || Canceled()) return;
            checking.Message = "Opening last session…";
            if (decision.Action == WorkspaceStartupAction.Recover)
            {
                ui.Notify("No saved layout for the last session. Choose a session on the Sessions page.", NoticeSeverity.Warning);
                // Opening the tool synchronously starts the catalog's first refresh.
                startupRecoveryWorkspace = id;
                try { await ui.SessionsUi.OpenSessionCatalogAsync(); }
                finally { startupRecoveryWorkspace = null; }
                return;
            }
            var result = await ui.SessionsUi.OpenCatalogEntryAsync(id, Canceled);
            if (ui.SessionsUi.openingWorkspace || Canceled()) return;
            if (ui.SessionsUi.FindOpenWorkspace(id) is not { } target)
            {
                ui.Notify(result, NoticeSeverity.Warning);
                return;
            }
            if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop &&
                desktop.MainWindow == ui) desktop.MainWindow = target;
            ui.Close();
        }
        // Says why the saved data was refused, for example another database format.
        catch (InvalidDataException e)
        {
            if (!ui.SessionsUi.openingWorkspace && !Canceled()) ui.Notify(e.Message, NoticeSeverity.Failure);
        }
        catch (Exception e) when (TerminalWindow.IsMainSnapshotFailure(e) || e is TimeoutException or OperationCanceledException)
        {
            if (!ui.SessionsUi.openingWorkspace && !Canceled())
                ui.Notify("Could not reopen the last session. Choose it on the Sessions page.", NoticeSeverity.Failure);
        }
    }
}
