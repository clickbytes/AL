using AL.Commands;

namespace AL.Desktop;

// Whether the window can run a command or open a terminal now.
internal sealed partial class TerminalWindow
{
    private bool CommandsAvailable => !closing && !AlDialogHost.For(this).IsOpen;

    private string? LaunchBlocker => !controller.Connected ? "Connect to the session host first."
        : Phases.IsOpeningScreen || controller.Busy ? "Wait for the current host operation to finish."
        : controller.Shells.Count == 0 ? "No shell is available on this host."
        : !AllowsAction(CapabilityRegistry.NewSession) ? "A new terminal cannot be started now."
        : null;

    internal bool CanLaunch => LaunchBlocker is null;

    private bool CanCreateWorkspace => !closing && !openingWorkspace && AllowsAction(CapabilityRegistry.NewSession);

    private CommandTarget CaptureCommandTarget(Guid? view) => new(ActiveController, view, navigation.Revision);

    private string? CommandBlocker(CommandTarget target) =>
        target.Blocker(ActiveController, ActiveViewId, navigation.Revision, closing);

    private Func<bool> CapturePaletteTarget(Guid? view)
    {
        var target = CaptureCommandTarget(view);
        return () => CommandsAvailable && CommandBlocker(target) is null;
    }
}
