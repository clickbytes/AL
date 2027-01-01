using AL.Agents;
using AL.Session.Contracts;
using Avalonia.Platform.Storage;

namespace AL.Desktop;

/// <summary>Per-window tools for choosing accounts, recovering existing sessions and explicitly starting new ones.</summary>
internal sealed class RecoveryParts
{
    internal RecoveryParts(WindowContext window, AgentResumeState state, TerminalLaunch launch, RecoveryPlacement placement,
        EndedPanes ended, EndedPaneActions endActions, RecoverySsh ssh, RecoveryArchive archive,
        RecoveryButton button, Func<IStorageProvider> storage, Func<AgentLaunch, Guid?, Task<SessionInfo?>> startAgent,
        SessionReport report, Func<SessionController> newController, Func<Task> openRecovery)
    {
        Placement = placement;
        Ssh = ssh;
        Archive = archive;
        var own = window.Windows.Own;
        Profiles = new(window.Workspace, window.Life, window.Notices);
        Editor = new(window.Workspace, window.Life, Profiles, window.Dialogs, window.Notices, window.Brushes,
            launch.Dialogs, button, storage);
        Prompts = new RecoveryPrompts(window.Dialogs, window.Notices, window.Brushes, launch.Dialogs, button);
        Agents = new(window.Windows, state, window.Identities, Profiles, Prompts, window.Notices,
            window.Services.Conversations, window.Services.SessionProfiles, startAgent);
        Tools = new(own, window.Defaults, launch, state, Profiles, Agents, window.Notices, window.Opener);

        var attempts = new ScreenProfileRecovery();
        var pane = new RestoredPaneStart(own, window.Identities, placement, ended, window.Activity, window.Notices, window.Layout);
        Starts = new(own, pane, window.Defaults, window.Services.SessionProfiles, attempts, report,
            newController, launch, window.Notices);
        Screen = new(own, window.Navigation, window.Identities, launch, Profiles, attempts, Starts, window.Notices, window.Dialogs);
        Group = new(Screen, Profiles, window.Life, window.Notices);
        var observer = new RecoveredObserver(own, window.Identities, placement, window.Notices, window.Activity, window.Layout);
        Menu = new(observer, ssh, endActions, Screen, Agents, openRecovery);
        Unavailable = new(own, placement, Menu, ended);
    }

    internal RecoveryPrompts Prompts { get; }
    internal RecoveryProfiles Profiles { get; }
    internal RecoveryEditor Editor { get; }
    internal RecoveredAgents Agents { get; }
    internal RecoveryTool Tools { get; }
    internal RecoveryPlacement Placement { get; }
    internal RecoverySsh Ssh { get; }
    internal RecoveryArchive Archive { get; }
    internal RecoveryMenu Menu { get; }
    internal SavedPaneStarts Starts { get; }
    internal ScreenRecovery Screen { get; }
    internal SessionRecoveryGroup Group { get; }
    internal UnavailablePane Unavailable { get; }
}
