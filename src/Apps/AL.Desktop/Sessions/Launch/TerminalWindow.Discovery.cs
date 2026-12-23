using AL.Discovery;
using Avalonia.Controls;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private readonly DiscoveryController discovery = new();
    private bool discoveringCli
    {
        get => discovery.Busy;
        set => discovery.Busy = value;
    }

    private async Task ChooseCliAsync()
    {
        if (closing || controller.Busy || !controller.Connected || discoveringCli) return;
        var generation = controller.Generation;
        bool CurrentHost() => !closing && controller.Connected && controller.Generation == generation;
        await discovery.RunAsync(PickCliAsync, snapshot => ReviewCliAsync(snapshot), CurrentHost,
            (approval, launch) => controller.Busy ? Task.CompletedTask :
                controller.CreateCliAsync(approval, launch.Arguments, launch.WorkingDirectory, terminal.GridSize, preferredDomain),
            controller.SetMessage);
        if (!closing && !alcPanel.IsVisible) terminal.Focus();
    }

    private CliLaunchDialogs? cliDialogs;
    private CliLaunchDialogs CliDialogs => cliDialogs ??= new(this, () => DialogTheme,
        () => new(Surface, Text, Muted, Accent), ActionButton);

    private Task<CliCandidate?> PickCliAsync() => CliDialogs.PickAsync();

    internal Task<CliLaunchInput?> ReviewCliAsync(CliApprovalSnapshot snapshot, SessionRecoveryProfile? recovery = null) =>
        RememberedApprovals.Open().ReviewAsync(snapshot,
            comparison => CliDialogs.ShowReviewAsync(snapshot, comparison, recovery), controller.SetMessage);

    private Window CliDialog(string title, double width, Control content) => CliDialogs.Dialog(title, width, content);

    private static TextBlock CliText(string text, IBrush brush) => CliLaunchDialogs.Line(text, brush);

    private static StackPanel CliActions(params Button[] buttons) => CliLaunchDialogs.Actions(buttons);

    private static string[] PathEntries() => DiscoveryController.PathEntries();
    private static string[] PathExtensions() => DiscoveryController.PathExtensions();
}
