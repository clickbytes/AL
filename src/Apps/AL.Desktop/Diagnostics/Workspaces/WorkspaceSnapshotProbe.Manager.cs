using AL.Workspaces;
using Avalonia;
using Avalonia.Automation;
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
        var localPid = window.Controller.OwnerProcessId;
        var otherPid = localPid == 1320 ? 1321 : 1320;
        var unavailablePid = localPid == 4500 ? 4501 : 4500;
        HostEntry[] entries =
        [
            new(localPid, "Current", [], true, window.Controller.OwnerStartedUtcTicks),
            new(otherPid, "Release · 0ac932b5", [1104, 1172, 2220], true, 100),
            new(unavailablePid, "Earlier build", [4568], false)
        ];
        var initial = new TaskCompletionSource<HostEntry[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        var refresh = new TaskCompletionSource<HostEntry[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        var launch = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var loads = 0;
        var manager = window.ShowManagerAsync(() => ++loads == 1 ? initial.Task : refresh.Task, _ => launch.Task);
        await WaitAsync(() => ProbeDialog(window, "Session Manager") is not null, "SM dialog", token);
        var dialog = ProbeDialog(window, "Session Manager")!;
        Button? HostButton(string label) => dialog.GetVisualDescendants().OfType<Button>()
            .SingleOrDefault(button => AutomationProperties.GetName(button) == label);
        bool Status(string prefix) => dialog.GetVisualDescendants().OfType<TextBlock>()
            .Any(text => text.Text?.StartsWith(prefix, StringComparison.Ordinal) == true);
        await WaitAsync(() => Status("Checking available hosts"), "SM initial load shown", token);
        initial.SetResult(entries);
        await WaitAsync(() => HostButton("Open host") is { IsEnabled: true }, "SM host inventory populated", token);
        var originalOpen = HostButton("Open host")!;
        Require(HostButton("Unavailable") is { IsEnabled: false } &&
            HostButton("All terminals") is { IsEnabled: true }, "SM host actions");
        Click(FindButton(dialog, "Refresh"));
        await WaitAsync(() => Status("Refreshing hosts") && !originalOpen.IsEnabled &&
            ReferenceEquals(HostButton("Open host"), originalOpen), "SM refresh preserves rows", token);
        refresh.SetResult(entries);
        await WaitAsync(() => HostButton("Open host") is { IsEnabled: true }, "SM refresh finished", token);
        Click(HostButton("Open host")!);
        await WaitAsync(() => HostButton($"Opening host {otherPid}…") is { IsEnabled: false } &&
            FindButton(dialog, "Close").IsEnabled, "SM targeted launch busy", token);
        launch.SetResult();
        await WaitAsync(() => Status("Launch request sent") &&
            HostButton("Launch requested") is { IsEnabled: false }, "SM launcher acknowledgement", token);
        Click(FindButton(dialog, "Refresh"));
        await WaitAsync(() => loads == 3 && Status($"{entries.Length} hosts") &&
            HostButton("Launch requested") is { IsEnabled: false },
            "SM acknowledgement survives rereading the same identity", token);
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
