using AL.Discovery;

namespace AL.Desktop;

internal sealed class RecoveryTool(IOpenWindow window, LaunchDefaults defaults, TerminalLaunch launch,
    AgentResumeState state, RecoveryProfiles profiles, RecoveredAgents agents, INotices notices, IScreenOpener opener)
{
    // This is a manually requested launch. It never schedules a retry or replays screen text.
    internal async Task ReviewSavedToolAsync()
    {
        if (launch.Discovering || state.Running || window.Host.Busy || !window.Host.Connected || window.Phases.IsClosing) return;
        var id = window.Workspace.Id;
        var generation = window.Host.Generation;
        var domain = defaults.Domain;
        bool Current() => !window.Phases.IsClosing && window.Workspace.Id == id && generation == window.Host.Generation &&
            window.Host.Connected && !window.Host.Busy && defaults.Domain == domain;
        SessionRecoveryProfile? profile;
        launch.Discovering = true;
        try { profile = await profiles.ReadRecoveryProfileAsync(); }
        finally { launch.Discovering = false; }
        if (profile is null || !Current()) return;
        if (profile.Tool.Length == 0) notices.Post("Choose a tool under Folder and tool after a restart first.", NoticeSeverity.Warning);
        else if (RecoveryAccounts.Uses(profile.Tool)) await agents.ResumeSavedAgentAsync(profile, Current);
        else await ReviewSavedSshAsync(profile, domain, Current);
    }

    private async Task ReviewSavedSshAsync(SessionRecoveryProfile profile, string? domain, Func<bool> current)
    {
        launch.Discovering = true;
        try
        {
            profile.Validate();
            var candidate = await Task.Run(() => CliDiscovery.ManualCandidate("generic",
                Path.Combine(Environment.SystemDirectory, "OpenSSH", "ssh.exe")));
            if (!current()) return;
            if (candidate is null)
            {
                if (!await launch.Dialogs.Dialogs.ConfirmAsync("Locate recovery tool?",
                    "Choose a native ssh.exe for review. Script wrappers are not supported.", "Choose executable", ConfirmationKind.Neutral))
                    return;
                candidate = await launch.Dialogs.PickAsync();
            }
            if (candidate is null || !current()) return;
            if (!candidate.CanRequestApproval || !string.Equals(Path.GetFileName(candidate.FullPath),
                "ssh.exe", StringComparison.OrdinalIgnoreCase))
            {
                notices.Post("Choose a native ssh.exe. No tool was started.", NoticeSeverity.Warning);
                return;
            }
            var snapshot = await Task.Run(() => CliDiscovery.PrepareApproval(candidate, DiscoveryController.PathEntries(), DiscoveryController.PathExtensions()));
            if (snapshot is null || !current())
            {
                notices.Post("Recovery tool is unavailable or changed.", NoticeSeverity.Warning);
                return;
            }
            var reviewed = await launch.ReviewAsync(snapshot, profile);
            if (reviewed is null || !current()) return;
            var approval = await Task.Run(() => CliDiscovery.Approve(snapshot, DiscoveryController.PathEntries(), DiscoveryController.PathExtensions()));
            if (approval is null || await profiles.ReadRecoveryProfileAsync() != profile || !current())
            {
                notices.Post("Recovery context changed. Review the saved tool again.", NoticeSeverity.Warning);
                return;
            }
            profile.Validate();
            await opener.OpenAsync(PaneStart.Program(approval, reviewed.Arguments, reviewed.WorkingDirectory, domain,
                opener.StartingGrid));
        }
        catch (Exception e) when (RecoveryProfiles.RecoveryError(e))
        {
            notices.Post("Cannot launch the saved tool. Check its executable, reference and recovery folder.", NoticeSeverity.Failure);
        }
        finally { launch.Discovering = false; }
    }
}
