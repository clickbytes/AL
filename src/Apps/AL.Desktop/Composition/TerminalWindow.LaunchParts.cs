using AL.Discovery;
using Avalonia.Controls;
using Avalonia.Media;

namespace AL.Desktop;

// Entry points still used by commands, recovery, settings and the screen menus.
internal sealed partial class TerminalWindow
{
    private readonly LaunchDefaults launchDefaults = new();
    private string? defaultShell { get => launchDefaults.Shell; set => launchDefaults.Shell = value; }
    private TerminalLaunch Launch => parts.Terminals.Launch;
    private ShellStarter Shells => Launch.Shells;
    private IReadOnlyList<string> OfferedShells => Launch.OfferedShells;
    private string ShellChoiceName(string shell) => Launch.ShellChoiceName(shell);
    private bool discoveringCli { get => Launch.Discovering; set => Launch.Discovering = value; }
    private Task ChooseCliAsync() => Launch.ChooseAsync(() => alcPanel.IsVisible);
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
        parts.Terminals.Ssh.LaunchAsync(profile, split, CaptureSshSplit, NoRoomToSplit);

    private SshSplit? CaptureSshSplit(WorkspaceAxis axis) => CaptureSplit(axis) is { } target
        ? new(target.Domain, (start, installed) => SplitAsync(target, start, Refuse, installed)) : null;

    internal IEnumerable<WorkspaceCommand> FailedSshCommands() => parts.Terminals.Ssh.ReconnectCommands(
        connectionProfiles, (screen, pane, view) => ReconnectSavedSshAsync(screen, pane, view));

    internal Task ReconnectSshPaneAsync(Guid tab, Guid pane, ConnectionProfile profile) =>
        parts.Terminals.Reconnect.ReconnectAsync(tab, pane, profile, new(ReportFromTerminal,
            (replacement, generation) => new Pane(replacement, ActivateWorkspacePane, committedTheme,
                InputScopes, PaneAgents.Of(Services)) { ExpectedGeneration = generation },
            ConfigurePaneMenu, ReplaceRecoveredPane,
            (screen, id, session, generation, end) => ShowPaneEnd(screen, id, session, generation, end, end.Frame)));
}
