using AL.Discovery;
using AL.Session.Contracts;

namespace AL.Desktop;

internal sealed record CustomShellLaunch(CliApproval Approval, string[] Arguments, string Folder);

/// <summary>
/// Approves the user's own executable for one start. An unchanged, already approved file needs no question; a new or
/// changed one is reviewed first.
/// </summary>
internal sealed class CustomShellStart(Func<CustomShellSettings?> read,
    Func<CliApprovalSnapshot, CliApprovalComparison, CustomShellSettings, string, Task<CliLaunchInput?>> review,
    Func<RememberedApprovals> remembered)
{
    internal static CustomShellStart For(Func<CliLaunchDialogs> dialogs) => new(
        () => DesktopPreferencesStore.Open().Read().Preferences.CustomShell,
        (snapshot, comparison, shell, folder) => dialogs().ShowReviewAsync(snapshot, comparison, null, folder,
            shell.Arguments.Length == 0 ? "No arguments." :
                "Arguments from Settings, one per line:\n" + string.Join('\n', shell.Arguments)),
        RememberedApprovals.Open);

    /// <summary>Null when the shell must not start. The reason is reported.</summary>
    internal async Task<CustomShellLaunch?> ApproveAsync(string? folder, Action<string> report)
    {
        CustomShellSettings? shell;
        try { shell = await Task.Run(read); }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            return Stop("Desktop settings could not be read. Try again.");
        }
        if (shell is null)
            return Stop("The custom shell is not set. Choose it in Settings, or pick another shell.");
        var name = shell.FileName;
        if (await Task.Run(() => CliDiscovery.ManualCandidate(KnownShells.Custom, shell.ExecutablePath)) is not { CanRequestApproval: true } candidate)
            return Stop(File.Exists(shell.ExecutablePath)
                ? $"{name} is not a local native executable. Choose another custom shell in Settings."
                : $"The custom shell {name} is missing. Choose it again in Settings, or pick another shell.");
        var snapshot = await Task.Run(() => CliDiscovery.PrepareApproval(candidate, [], []));
        if (snapshot is null) return Stop($"{name} cannot be read. Choose the custom shell again in Settings.");
        var approvals = remembered();
        var chosen = folder ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if ((await approvals.CompareAsync(snapshot)).Change != CliApprovalChange.Unchanged)
        {
            var input = await approvals.ReviewAsync(snapshot,
                comparison => review(snapshot, comparison, shell, chosen), report);
            if (input is null) return Stop($"{name} was not started.");
            chosen = input.WorkingDirectory;
        }
        var approval = await Task.Run(() => CliDiscovery.Approve(snapshot, [], []));
        return approval is null ? Stop($"{name} changed. Start it again to review it.")
            : new CustomShellLaunch(approval, shell.Arguments, chosen);

        CustomShellLaunch? Stop(string message)
        {
            report(message);
            return null;
        }
    }
}
