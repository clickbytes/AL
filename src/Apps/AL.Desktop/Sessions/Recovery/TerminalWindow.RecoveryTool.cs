using AL.Discovery;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    // This is a manually requested launch. It never schedules a retry or replays screen text.
    internal async Task ReviewSavedToolAsync()
    {
        if (discoveringCli || resumingAgent || controller.Busy || !controller.Connected || closing) return;
        var id = Workspace.Id;
        var generation = controller.Generation;
        var domain = preferredDomain;
        bool Current() => !closing && Workspace.Id == id && generation == controller.Generation &&
            controller.Connected && !controller.Busy && preferredDomain == domain;
        SessionRecoveryProfile? profile;
        discoveringCli = true;
        try { profile = await ReadRecoveryProfileAsync(); }
        finally { discoveringCli = false; }
        if (profile is null || !Current()) return;
        if (profile.Tool.Length == 0) Notify("Choose a tool under Folder and tool after a restart first.", NoticeSeverity.Warning);
        else if (RecoveryAccounts.Uses(profile.Tool)) await ResumeSavedAgentAsync(profile, Current);
        else await ReviewSavedSshAsync(profile, domain, Current);
    }

    private async Task ReviewSavedSshAsync(SessionRecoveryProfile profile, string? domain, Func<bool> current)
    {
        discoveringCli = true;
        try
        {
            profile.Validate();
            var candidate = await Task.Run(() => CliDiscovery.ManualCandidate("generic",
                Path.Combine(Environment.SystemDirectory, "OpenSSH", "ssh.exe")));
            if (!current()) return;
            if (candidate is null)
            {
                if (!await Dialogs.ConfirmAsync("Locate recovery tool?",
                    "Choose a native ssh.exe for review. Script wrappers are not supported.", "Choose executable", ConfirmationKind.Neutral))
                    return;
                candidate = await PickCliAsync();
            }
            if (candidate is null || !current()) return;
            if (!candidate.CanRequestApproval || !string.Equals(Path.GetFileName(candidate.FullPath),
                "ssh.exe", StringComparison.OrdinalIgnoreCase))
            {
                Notify("Choose a native ssh.exe. No tool was started.", NoticeSeverity.Warning);
                return;
            }
            var snapshot = await Task.Run(() => CliDiscovery.PrepareApproval(candidate, PathEntries(), PathExtensions()));
            if (snapshot is null || !current())
            {
                Notify("Recovery tool is unavailable or changed.", NoticeSeverity.Warning);
                return;
            }
            var launch = await ReviewCliAsync(snapshot, profile);
            if (launch is null || !current()) return;
            var approval = await Task.Run(() => CliDiscovery.Approve(snapshot, PathEntries(), PathExtensions()));
            if (approval is null || await ReadRecoveryProfileAsync() != profile || !current())
            {
                Notify("Recovery context changed. Review the saved tool again.", NoticeSeverity.Warning);
                return;
            }
            profile.Validate();
            await OpenScreenAsync(PaneStart.Program(approval, launch.Arguments, launch.WorkingDirectory, domain,
                StartingGrid));
        }
        catch (Exception e) when (RecoveryError(e))
        {
            Notify("Cannot launch the saved tool. Check its executable, reference and recovery folder.", NoticeSeverity.Failure);
        }
        finally { discoveringCli = false; }
    }
}
