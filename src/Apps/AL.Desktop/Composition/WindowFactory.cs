using Avalonia.Controls;

namespace AL.Desktop;

/// <summary>Builds an unshown window and gives each operation only its destination.</summary>
internal sealed class WindowFactory(AppServices services, WorkspaceContext workspace,
    Func<Action<SessionController>?> paneConnecting) : IWindowFactory
{
    public INewWindow CreateHome() => new TerminalWindow(false, WorkspaceContext.Create(), services: services).Seen;

    public INewWindow Create(WindowRequest request) => new TerminalWindow(
        diagnostic: !request.OpensFirstScreen, request.Workspace, request.OpensFirstScreen, services)
    {
        FirstScreenFolder = request.Folder, PaneConnecting = paneConnecting()
    }.Seen;

    internal ScreenReceiver CreateForScreen() => new TerminalWindow(true, workspace, services: services).ScreenUi.Receiver;

    internal PaneDestinationWindow CreateForPane()
    {
        var target = new TerminalWindow(diagnostic: true, workspace: workspace, services: services)
            { WindowState = WindowState.Maximized, PaneConnecting = paneConnecting() };
        target.PaneConnecting?.Invoke(target.controller);
        return new(target.Seen, target.Context.Opener, target.PaneUi.identities, target.LayoutUpdates);
    }

    internal static WindowRestoration CreateForRestore(WorkspaceContext workspace, AppServices? services) =>
        new TerminalWindow(diagnostic: true, workspace: workspace, services: services).Saving.Restoration;
}
