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
                    $"Choose a native {profile.Tool}.exe for review. Script wrappers are not supported.", "Choose executable", ConfirmationKind.Neutral))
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
            var started = await controller.CreateCliAsync(approval, launch.Arguments, launch.WorkingDirectory, terminal.GridSize, domain);
            if (started is { Exited: false } && Current() && controller.Current?.Id == started.Id &&
                profile.Tool is "codex" or "claude")
                controller.SetMessage(profile.Reference.Length == 0
                    ? "Select a conversation in the provider's terminal."
                    : "Resume requested. Check the conversation in the provider's terminal.");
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
        return RecoveryExecutable.Resolve(tool, CliDiscovery.Scan(PathEntries(), PathExtensions()));
    }
}

internal static class RecoveryExecutable
{
    internal static CliCandidate? Resolve(string tool, IReadOnlyList<CliCandidate> candidates)
    {
        var direct = candidates.FirstOrDefault(candidate =>
            candidate.ProviderId == tool && candidate.CanRequestApproval &&
            string.Equals(Path.GetFileName(candidate.FullPath), tool + ".exe", StringComparison.OrdinalIgnoreCase));
        if (direct is not null || tool != "codex") return direct;

        // A global npm install puts a script on PATH. Only offer its native binary
        // for independent review. Never parse, invoke or trust the wrapper.
        foreach (var root in candidates.Where(c => c.ProviderId == "codex" && c.FileKind == CliFileKind.Wrapper)
            .Select(c => Path.GetDirectoryName(c.FullPath)!).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var package = Path.Combine(root, "node_modules", "@openai", "codex");
            foreach (var vendor in new[]
            {
                Path.Combine(package, "node_modules", "@openai", "codex-win32-x64", "vendor"),
                Path.Combine(package, "vendor")
            })
            {
                var target = Path.Combine(vendor, "x86_64-pc-windows-msvc");
                foreach (var subfolder in new[] { "bin", "codex" })
                    if (CliDiscovery.ManualCandidate("codex", Path.Combine(target, subfolder, "codex.exe"))
                        is { CanRequestApproval: true } native) return native;
            }
        }
        return null;
    }
}
