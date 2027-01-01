using AL.Discovery;
using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>Shell choices and CLI discovery share the launch defaults of this one window.</summary>
internal sealed class TerminalLaunch(SessionController host, SettingsPresenter settings, LaunchDefaults defaults,
    IWindowLife life, IActivePane active, IScreenOpener opener, INotices notices, Func<CliLaunchDialogs> createDialogs)
{
    private readonly DiscoveryController discovery = new();
    internal CliLaunchDialogs Dialogs => field ??= createDialogs();
    internal ShellStarter Shells => field ??= new(CustomShellStart.For(() => Dialogs));

    // Agent approval and CLI discovery ask questions through the same review dialogs.
    internal bool Discovering
    {
        get => discovery.Busy;
        set => discovery.Busy = value;
    }

    internal IReadOnlyList<string> OfferedShells =>
        ShellSelection.Offered(host.Shells, settings.Current.CustomShell is not null);

    // Choices include the custom file name. A running or saved terminal stays "Custom shell".
    internal string ShellChoiceName(string shell) =>
        shell == KnownShells.Custom && settings.Current.CustomShell is { } custom
            ? custom.FileName : WorkspaceStyle.ProfileLabel(shell);

    internal async Task ChooseAsync(Func<bool> commandsVisible)
    {
        if (life.Ending || host.Busy || !host.Connected || Discovering) return;
        var generation = host.Generation;
        bool CurrentHost() => !life.Ending && host.Connected && host.Generation == generation;
        await discovery.RunAsync(() => Dialogs.PickAsync(), snapshot => ReviewAsync(snapshot), CurrentHost,
            (approval, launch) => host.Busy ? Task.CompletedTask : opener.OpenAsync(PaneStart.Program(
                approval, launch.Arguments, launch.WorkingDirectory, defaults.Domain, opener.StartingGrid)),
            notices.Post);
        if (!life.Ending && !commandsVisible()) active.Terminal.Focus();
    }

    internal Task<CliLaunchInput?> ReviewAsync(CliApprovalSnapshot snapshot, SessionRecoveryProfile? recovery = null) =>
        RememberedApprovals.Open().ReviewAsync(snapshot,
            comparison => Dialogs.ShowReviewAsync(snapshot, comparison, recovery), notices.Refuse);
}
