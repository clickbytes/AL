using AL.Discovery;
using Avalonia.Controls;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed class ProgramsBindings(TerminalWindow ui)
{
    internal readonly LaunchDefaults launchDefaults = new();
    internal string? defaultShell { get => launchDefaults.Shell; set => launchDefaults.Shell = value; }
    internal TerminalLaunch Launch => ui.parts.Terminals.Launch;
    internal ShellStarter Shells => Launch.Shells;
    internal IReadOnlyList<string> OfferedShells => Launch.OfferedShells;
    internal string ShellChoiceName(string shell) => Launch.ShellChoiceName(shell);
    internal bool discoveringCli { get => Launch.Discovering; set => Launch.Discovering = value; }
    internal Task ChooseCliAsync() => Launch.ChooseAsync(() => ui.alcPanel.IsVisible);
    private CliLaunchDialogs CliDialogs => Launch.Dialogs;
    private Task<CliCandidate?> PickCliAsync() => CliDialogs.PickAsync();

    internal Task<CliLaunchInput?> ReviewCliAsync(CliApprovalSnapshot snapshot, SessionRecoveryProfile? recovery = null) =>
        Launch.ReviewAsync(snapshot, recovery);
    private Window CliDialog(string title, double width, Control content) => CliDialogs.Dialog(title, width, content);
    private static TextBlock CliText(string text, IBrush brush) => CliLaunchDialogs.Line(text, brush);
    private static StackPanel CliActions(params Button[] buttons) => CliLaunchDialogs.Actions(buttons);
    private static string[] PathEntries() => DiscoveryController.PathEntries();
    private static string[] PathExtensions() => DiscoveryController.PathExtensions();

    private Task LaunchSshProfileAsync(ConnectionProfile profile, WorkspaceAxis? split) =>
        ui.parts.Terminals.Ssh.LaunchAsync(profile, split, CaptureSshSplit, PaneUiBindings.NoRoomToSplit);

    private SshSplit? CaptureSshSplit(WorkspaceAxis axis) => ui.PaneUi.CaptureSplit(axis) is { } target
        ? new(target.Domain, (start, installed) => ui.PaneUi.SplitAsync(target, start, ui.PaneUi.Refuse, installed)) : null;

    internal IEnumerable<WorkspaceCommand> FailedSshCommands() => ui.parts.Terminals.Ssh.ReconnectCommands(
        connectionProfiles, (screen, pane, view) => ui.SessionsUi.ReconnectSavedSshAsync(screen, pane, view));

    internal Task ReconnectSshPaneAsync(Guid tab, Guid pane, ConnectionProfile profile) =>
        ui.parts.Terminals.Reconnect.ReconnectAsync(tab, pane, profile, new(ui.ReportFromTerminal,
            (replacement, generation) => new Pane(replacement, ui.PaneUi.ActivateWorkspacePane, ui.AppearanceUi.committedTheme,
                ui.InputScopes, PaneAgents.Of(ui.Services)) { ExpectedGeneration = generation },
            ui.PaneUi.ConfigurePaneMenu, ui.SessionsUi.ReplaceRecoveredPane,
            (screen, id, session, generation, end) => ui.Explorer.ShowPaneEnd(screen, id, session, generation, end, end.Frame)));

    internal const string ConnectionsPage = "Connections";
    internal ConnectionCatalogView? connectionsView;
    internal ConnectionCatalog Catalog => ui.parts.Commands.Catalog;
    internal ConnectionProfile[] connectionProfiles => Catalog.Profiles;

    private ConnectionLauncher Connections => field ??= new(Catalog, ui.paneState, ui.Context.Navigation, ui.Seen,
        ui.statusBar.Activity, ui.Notices, RefreshConnectionsAsync, LaunchSshProfileAsync,
        profile => { using var process = WindowsRdpLauncher.Start(profile); });

    internal ConnectionCommands ConnectionEntries => field ??= new(Catalog, Connections, ui.paneState,
        OpenConnectionsAsync, FailedSshCommands);
    internal static bool IsConnectionCatalogFailure(Exception error) => ConnectionCatalog.IsReadFailure(error);
    internal Task<bool> OpenConnectionsAsync() => ui.tools.OpenAsync(ConnectionsPage);

    internal async Task RefreshConnectionsAsync()
    {
        using var activity = connectionsView?.ReadingProfiles();
        await Catalog.RefreshAsync();
    }

    internal Task ConnectProfileAsync(ConnectionProfile expected, WorkspaceAxis? split, Guid? screen, Guid? pane) =>
        Connections.ConnectAsync(expected, split, screen, pane);

    internal ConnectionCatalogView BuildConnectionsView()
    {
        if (connectionsView is not null) Catalog.Changed -= connectionsView.SetProfiles;
        connectionsView = new ConnectionCatalogView(ui.AppearanceUi.committedTheme,
            () =>
            {
                foreach (var window in ui.Options.PreferenceWindows()) _ = window.Programs.RefreshConnectionsAsync();
            },
            (profile, split, _, _) => ConnectProfileAsync(profile, split,
                split.HasValue ? ui.PaneUi.displayedTab : null,
                split.HasValue ? ui.PaneUi.ActiveLayout?.ActivePaneId : null));
        Catalog.Changed += connectionsView.SetProfiles;
        connectionsView.SetProfiles(connectionProfiles, null);
        return connectionsView;
    }
}
