using AL.Workspaces;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace AL.Desktop;

internal static partial class WorkspaceSnapshotProbe
{
    private static async Task CheckManagerAsync(TerminalWindow window, string path, CancellationToken token)
    {
        Require(TerminalWindow.StartupEnabled, "SM startup enabled by default");
        var manager = window.ShowManagerAsync();
        await WaitAsync(() => ProbeDialog(window, "Session Manager") is not null, "SM dialog", token);
        var dialog = ProbeDialog(window, "Session Manager")!;
        Require(FindButton(dialog, "All terminals") is { IsEnabled: true }, "SM terminals of this host");
        var toggle = Named<CheckBox>(dialog, "ResumeOnStartup");
        Require(toggle.IsChecked == true, "SM default checked");
        toggle.IsChecked = false;
        toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Require(!TerminalWindow.StartupEnabled, "SM startup opt out");
        toggle.IsChecked = true;
        toggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Require(TerminalWindow.StartupEnabled, "SM startup enabled");
        PreviewProbe.Capture(window, Path.ChangeExtension(path, "manager.png"));
        Click(FindButton(dialog, "Close"));
        await manager;
    }

    private static async Task CheckStartupAsync(WorkspaceSnapshot snapshot, CancellationToken token, AL.Session.Contracts.SessionInfo? live = null, bool free = false)
    {
        var lifetime = (IClassicDesktopStyleApplicationLifetime)Application.Current!.ApplicationLifetime!;
        var launcher = TerminalWindow.StartupWindow();
        TerminalWindow? Restored() => lifetime.Windows.OfType<TerminalWindow>()
            .FirstOrDefault(w => w.Workspace.Id == snapshot.Info.WorkspaceId && w.IsVisible);
        try
        {
            launcher.Show();
            await WaitAsync(() => !launcher.IsVisible && Restored() is { } w && Panes(w).Count == 5 &&
                (live is null ? Panes(w).All(IsOwnerChangedPlaceholder) :
                    Panes(w).Any(view => (free ? view.Controller.Current?.Id == live.Id && view.Terminal.CanWrite :
                        Observes(view, live)) && view.Terminal.IsFocused &&
                        view.Controller.Frame is { } frame && HasSavedRunnerMarker(frame))),
                "SM automatic startup and active pane restoration", token);
            RequireResumedLayout(Restored()!.CaptureMainWindow(), snapshot.Windows.Single(), "SM startup");
            if (free)
            {
                var ready = Panes(Restored()!).Single(p => p.Terminal.CanWrite);
                var target = ready.Controller.ActiveWriter!.Value;
                await ready.Controller.WriteAsync("echo AL-AUTO-WRITER-OK\r", target);
                await WaitAsync(() => ready.Controller.Frame?.Runs.Any(run => run.Text.Trim() == "AL-AUTO-WRITER-OK") == true,
                    "SM free terminal accepts real input without takeover", token);
            }
        }
        finally
        {
            Require(TerminalWindow.StartupEnabled, "SM startup preference retained");
            if (Restored() is { } restored) await CloseAsync(restored);
            await CloseAsync(launcher);
        }
    }
}
