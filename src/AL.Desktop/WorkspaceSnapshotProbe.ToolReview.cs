using AL.Discovery;
using Avalonia.Controls;

namespace AL.Desktop;

internal static partial class WorkspaceSnapshotProbe
{
    // Review only. No external account or SSH endpoint is accessed.
    private static async Task CheckToolReviewAsync(TerminalWindow window, CancellationToken token)
    {
        var fixture = Path.Combine(AppContext.BaseDirectory, "TerminalFixture.exe");
        var candidate = CliDiscovery.ManualCandidate("generic", fixture)!;
        var snapshot = CliDiscovery.PrepareApproval(candidate, [], [])!;
        foreach (var tool in new[] { "codex", "claude", "ssh" })
        {
            var profile = new SessionRecoveryProfile(AppContext.BaseDirectory, tool,
                tool == "ssh" ? "example-host" : Guid.NewGuid().ToString("D"));
            var review = window.ReviewCliAsync(snapshot, profile);
            await WaitAsync(() => window.OwnedWindows.Any(w => w.Title == "Approve CLI launch"),
                "DS7 explicit CLI review", token);
            var dialog = window.OwnedWindows.Single(w => w.Title == "Approve CLI launch");
            var arguments = Named<TextBox>(dialog, "CliArguments");
            var directory = Named<TextBox>(dialog, "CliWorkingDirectory");
            var approve = Named<Button>(dialog, "ApproveAndLaunchCli");
            Require(!approve.IsEnabled && arguments.IsReadOnly && arguments.Text!.Contains(profile.Reference) &&
                directory.IsReadOnly && directory.Text == profile.Folder, "DS7 fixed arguments and opt-in context");
            Named<CheckBox>(dialog, "ConfirmRecoveryContext").IsChecked = true;
            Require(approve.IsEnabled, "DS7 allows review after context acknowledgement");
            Click(FindButton(dialog, "Cancel"));
            Require(await review is null, "DS7 cancelled without launching");
        }
    }
}
