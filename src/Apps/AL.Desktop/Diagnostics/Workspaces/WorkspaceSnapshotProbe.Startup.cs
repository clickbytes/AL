using AL.Workspaces;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.VisualTree;
using static AL.Desktop.ProbeSteps;

namespace AL.Desktop;

internal static partial class WorkspaceSnapshotProbe
{
    private static async Task CheckHomeStartupAsync(WorkspaceSnapshot saved, CancellationToken token)
    {
        var lifetime = (IClassicDesktopStyleApplicationLifetime)Application.Current!.ApplicationLifetime!;
        TerminalWindow.SetStartup(false);
        TerminalWindow? launcher = null;
        try
        {
            Require(!TerminalWindow.StartupEnabled && WorkspaceStorage.Open().LastSavedWorkspace() is not null,
                "Show Home is chosen while there is a session to reopen");
            launcher = TerminalWindow.StartupWindow();
            launcher.Show();
            await WaitAsync(() => launcher.GetVisualDescendants().OfType<WorkspaceToolHost>().SingleOrDefault() is
                { IsVisible: true, Current: WorkspaceToolHost.HomePage }, "Show Home starts on Home", token);
            Require(launcher.IsVisible && launcher.CaptureMainWindow() is null &&
                !lifetime.Windows.OfType<TerminalWindow>()
                    .Any(window => window.IsVisible && window.Workspace.Id == saved.Info.WorkspaceId),
                "Show Home restores no session");
        }
        finally
        {
            TerminalWindow.SetStartup(true);
            if (launcher is not null) await CloseAsync(launcher);
        }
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
                "automatic startup and active pane restoration", token);
            RequireResumedLayout(Restored()!.CaptureMainWindow(), snapshot.Windows.Single(), "startup");
            if (free)
            {
                var ready = Panes(Restored()!).Single(p => p.Terminal.CanWrite);
                var target = ready.Controller.ActiveWriter!.Value;
                await ready.Controller.WriteAsync("echo AL-AUTO-WRITER-OK\r", target);
                await WaitAsync(() => ready.Controller.Frame?.Runs.Any(run => run.Text.Trim() == "AL-AUTO-WRITER-OK") == true,
                    "free terminal accepts real input without takeover", token);
            }
        }
        finally
        {
            Require(TerminalWindow.StartupEnabled, "startup preference retained");
            if (Restored() is { } restored) await CloseAsync(restored);
            await CloseAsync(launcher);
        }
    }
}
