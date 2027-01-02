using Avalonia.Controls.ApplicationLifetimes;
using Avalonia;

namespace AL.Desktop;

internal sealed class WindowEndpoints(TerminalWindow window) : IActivePane,
    ICommandRunner, IWindowLife, IAskVoiceHost, INewWindow, IOpenWindows, IRedraw
{
    internal TerminalWindow Window => window;

    SessionController IActivePane.Controller => window.PaneUi.ActiveController;
    TerminalView IActivePane.Terminal => window.PaneUi.ActiveTerminal;
    Func<bool> IActivePane.Capture() => window.FileTools.CaptureLocationTarget();

    void IRedraw.Window() => window.Refresh();
    void IRedraw.Layout()
    {
        window.navigation.Invalidate();
        window.Refresh();
    }
    void IRedraw.Sessions() => window.TabBar.RefreshSessionTabs();
    void IRedraw.ScreenTabs() => window.TabBar.UpdateScreenTabLabels();
    void IRedraw.Overview() => window.Explorer.UpdateScreenOverview();

    bool ICommandRunner.Available => window.InputUi.CommandsAvailable;
    Task ICommandRunner.RunAsync(string id, string? variant) => window.CatalogUi.RunCommandAsync(id, variant);

    bool IWindowLife.Ending => window.closing;

    bool IAskVoiceHost.IsActive => window.IsActive;
    bool IAskVoiceHost.DialogOpen => window.Dialogs.IsOpen;
    event EventHandler? IAskVoiceHost.Deactivated
    {
        add => window.Deactivated += value;
        remove => window.Deactivated -= value;
    }
    bool IAskVoiceHost.ReducedVoiceEffects => window.AssistantUi.ReducedVoiceEffects;
    void IAskVoiceHost.PrepareVoice()
    {
        if (!window.isDiagnostic && window.settings.Current.IsEnabled(DesktopFeature.Stt))
            window.Services.Voice.Runtime.Prepare();
    }
    IVoiceSource IAskVoiceHost.CreateVoiceSource() => window.CreateVoiceSource();
    VoiceRecordingBorder IAskVoiceHost.AssistantRecordingBorder() => window.AssistantUi.AssistantRecordingBorder();
    void IAskVoiceHost.SetAskRecording(VoiceRecordingBorder? border) => window.AssistantUi.SetAskRecording(border);

    WorkspaceContext IOpenWindow.Workspace => window.Workspace;
    WorkspaceTabs IOpenWindow.Screens => window.Toolbar.tabs;
    IPanes IOpenWindow.Panes => window.paneState;
    WindowPhases IOpenWindow.Phases => window.Phases;
    SessionController IOpenWindow.Host => window.controller;
    INavigator IOpenWindow.Navigator => window.Navigate;
    IWindowPlace IOpenWindow.Place => window.place;
    WindowParts IOpenWindow.Parts => window.parts;
    void IOpenWindow.Close() => window.Close();

    void INewWindow.Show() => window.Show();
    void INewWindow.ShowBeside(IOpenWindow? neighbour, bool keepsPosition) =>
        window.place.ShowBeside((WindowPlace?)neighbour?.Place, keepsPosition);
    Task INewWindow.DiscardAsync() => window.CloseForRestoreRollbackAsync();

    // A transfer can still be preparing a hidden window. Keep this inventory distinct from the visible session tabs.
    private static IEnumerable<TerminalWindow> Registered =>
        (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Windows.OfType<TerminalWindow>() ?? [];

    internal static IEnumerable<IOpenWindow> CatalogWindows() => Registered.Select(open => open.Seen);
    internal static IEnumerable<ScreenReceiver> ScreenDestinations() => Registered.Select(open => open.ScreenUi.Receiver);
    internal IEnumerable<IOpenWindow> RecoveryWindows() => window.OpenTerminalWindows().OfType<TerminalWindow>().Select(open => open.Seen);

    IOpenWindow IOpenWindows.Own => this;
    IReadOnlyList<IOpenWindow> IOpenWindows.All => [.. window.TabBar.OpenSessionWindows().Select(open => open.Seen)];
}
