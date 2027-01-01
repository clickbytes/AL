using AL.Discovery;
using Avalonia.Controls;
using static AL.Desktop.ProbeSteps;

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
        foreach (var picker in tool == "ssh" ? new[] { false } : new[] { false, true })
        {
            var profile = new SessionRecoveryProfile(AppContext.BaseDirectory, tool,
                tool == "ssh" ? "example-host" : picker ? "" : Guid.NewGuid().ToString("D"));
            var review = window.ReviewCliAsync(snapshot, profile);
            await WaitAsync(() => ProbeDialog(window, "Approve CLI launch") is not null,
                "DS7 explicit CLI review", token);
            var dialog = ProbeDialog(window, "Approve CLI launch")!;
            var arguments = Named<TextBox>(dialog, "CliArguments");
            var directory = Named<TextBox>(dialog, "CliWorkingDirectory");
            var approve = Named<Button>(dialog, "ApproveAndLaunchCli");
            var expected = picker ? (tool == "codex" ? "[\"resume\"]" : "[\"--resume\"]") : null;
            Require(!approve.IsEnabled && arguments.IsReadOnly &&
                (picker ? arguments.Text == expected : arguments.Text!.Contains(profile.Reference)) &&
                directory.IsReadOnly && directory.Text == profile.Folder, "DS7 fixed arguments and opt-in context");
            Named<CheckBox>(dialog, "ConfirmRecoveryContext").IsChecked = true;
            Require(approve.IsEnabled, "DS7 allows review after context acknowledgement");
            if (picker)
            {
                Click(approve);
                var launch = await review;
                Require(launch is not null && launch.Arguments.SequenceEqual(profile.Arguments()) &&
                    launch.WorkingDirectory == profile.Folder, "Approved picker arguments without executing a CLI");
            }
            else
            {
                Click(FindButton(dialog, "Cancel"));
                Require(await review is null, "DS7 cancelled without launching");
            }
        }
    }
}
