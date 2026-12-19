using AL.Discovery;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    // This is a manually reviewed launch. It never schedules a retry or replays screen text.
    internal async Task ReviewSavedToolAsync()
    {
        if (discoveringCli || controller.Busy || !controller.Connected || closing) return;
        var id = Workspace.Id;
        var generation = controller.Generation;
        var domain = preferredDomain;
        bool Current() => !closing && Workspace.Id == id && generation == controller.Generation &&
            controller.Connected && !controller.Busy && preferredDomain == domain;
        discoveringCli = true;
        try
        {
            var profile = await ReadRecoveryProfileAsync();
            if (profile is null || !Current()) return;
            if (profile.Tool.Length == 0)
            {
                controller.SetMessage("Choose a tool in Session recovery settings first.");
                return;
            }
            profile.Validate();
            var candidate = await Task.Run(() => FindRecoveryTool(profile.Tool));
            if (!Current()) return;
            if (candidate is null)
            {
                if (!await ConfirmAsync("Locate recovery tool?",
                    $"Choose a native {profile.Tool}.exe for review. Script wrappers are not supported.", "Choose executable"))
                    return;
                candidate = await PickCliAsync();
            }
            if (candidate is null || !Current()) return;
            if (!candidate.CanRequestApproval || !string.Equals(Path.GetFileName(candidate.FullPath),
                profile.Tool + ".exe", StringComparison.OrdinalIgnoreCase))
            {
                controller.SetMessage($"Choose a native {profile.Tool}.exe. No tool was started.");
                return;
            }
            var snapshot = await Task.Run(() => CliDiscovery.PrepareApproval(candidate, PathEntries(), PathExtensions()));
            if (snapshot is null || !Current())
            {
                controller.SetMessage("Recovery tool is unavailable or changed.");
                return;
            }
            var launch = await ReviewCliAsync(snapshot, profile);
            if (launch is null || !Current()) return;
            var approval = await Task.Run(() => CliDiscovery.Approve(snapshot, PathEntries(), PathExtensions()));
            if (approval is null || await ReadRecoveryProfileAsync() != profile || !Current())
            {
                controller.SetMessage("Recovery context changed. Review the saved tool again.");
                return;
            }
            profile.Validate();
            await controller.CreateCliAsync(approval, launch.Arguments, launch.WorkingDirectory, terminal.GridSize, domain);
        }
        catch (Exception e) when (RecoveryError(e))
        {
            controller.SetMessage("Cannot launch the saved tool. Check its executable, reference and recovery folder.");
        }
        finally { discoveringCli = false; }
    }

    private static CliCandidate? FindRecoveryTool(string tool)
    {
        if (tool == "ssh")
            return CliDiscovery.ManualCandidate("generic", Path.Combine(Environment.SystemDirectory, "OpenSSH", "ssh.exe"));
        return CliDiscovery.Scan(PathEntries(), PathExtensions()).FirstOrDefault(candidate =>
            candidate.ProviderId == tool && candidate.CanRequestApproval &&
            string.Equals(Path.GetFileName(candidate.FullPath), tool + ".exe", StringComparison.OrdinalIgnoreCase));
    }
}
