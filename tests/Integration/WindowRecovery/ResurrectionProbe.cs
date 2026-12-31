using System.Diagnostics;
using AL.Session.Client;
using AL.Session.Contracts;
using AL.Workspaces;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;

namespace AL.Desktop;

// Compiled only into the private WindowRecovery copy. Exit without closing a window
// so normal final saves and detach calls cannot make a broken crash recovery pass.
internal static partial class WindowRecoveryProbe
{
    internal static Window Resurrect(IClassicDesktopStyleApplicationLifetime lifetime, string path, string step)
    {
        Require(Guid.TryParse(Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE"), out var instance) &&
            instance != Guid.Empty, "isolated_instance");
        lifetime.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        Avalonia.Visual.OpacityProperty.OverrideDefaultValue<TerminalWindow>(0);
        Avalonia.Controls.Window.ShowActivatedProperty.OverrideDefaultValue<TerminalWindow>(false);
        Avalonia.Controls.Window.ShowInTaskbarProperty.OverrideDefaultValue<TerminalWindow>(false);
        var launcher = step is "resume" or "finish" ? TerminalWindow.StartupWindow() :
            new TerminalWindow(diagnostic: true) { ShowsHomeWithoutScreen = true };
        launcher.Opened += async (_, _) =>
        {
            try
            {
                if (step == "cleanup") await EndFixtureAsync();
                else await CheckResurrectionAsync(lifetime, launcher, path, step);
                Environment.Exit(0);
            }
            catch (Exception failure)
            {
                File.AppendAllText(path, $"FAIL {step} {failure}\n");
                Environment.Exit(1);
            }
        };
        return launcher;
    }

    private static async Task CheckResurrectionAsync(IClassicDesktopStyleApplicationLifetime lifetime,
        TerminalWindow launcher, string path, string step)
    {
        SessionController controller;
        if (step == "start")
        {
            controller = launcher.Controller;
            await controller.StartAsync();
            Require(controller.Connected && controller.Sessions.Count == 0, "fresh_host");
            await controller.CreateAsync("powershell", launcher.Terminal.GridSize);
            await UntilAsync(() => controller.CanWrite && controller.Frame is { } frame && Prompt(frame), "shell_input");
            await controller.WriteAsync("'AL-SCROLL-' + 'SENTINEL'; 1..220; .\\TerminalFixture.exe A\r",
                controller.ActiveWriter!.Value);
            await UntilAsync(() => controller.Frame is { } frame && HasMarker(frame), "fixture_ready");
            await controller.WriteAsync("tick\r", controller.ActiveWriter!.Value);
            await UntilAsync(() => Tick(controller.Frame) >= 2 &&
                WorkspaceStorage.Open().Latest(launcher.Workspace.Id) is not null, "initial_save");
            launcher.ConfigureProbeDock();
            launcher.WindowState = WindowState.Maximized;
            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Background);
            // Require a save made after the last edit, with the dispatcher stopped.
            var before = Tick(controller.Frame);
            Thread.Sleep(TimeSpan.FromSeconds(3));
            var saved = WorkspaceStorage.Open().Latest(launcher.Workspace.Id)!;
            Require(saved.Windows.Single().Mode == WorkspaceWindowMode.Maximized, "stalled_layout");
            Require(saved.Windows.Single().Dock is { Visible: true, View: WorkspaceDockView.Sessions, Width: 340 },
                "stalled_dock");
            await UntilAsync(() => Tick(controller.Frame) > before, "output_after_stall");
        }
        else
        {
            TerminalWindow? Restored() => lifetime.Windows.OfType<TerminalWindow>()
                .FirstOrDefault(w => w != launcher && w.IsVisible);
            await UntilAsync(() => Restored()?.ExitProbeController is { CanWrite: true } ready && Tick(ready.Frame) > 0,
                "startup_writer");
            var restored = Restored()!;
            Require(restored.ProbeDockVisible, "restored_dock");
            controller = restored.ExitProbeController;
        }

        var session = controller.Current!;
        Require(controller.CanWrite && await MarkerInScrollbackAsync(controller), "scrollback_marker");
        var tick = Tick(controller.Frame);
        if (step == "finish")
        {
            await controller.WriteAsync("stop\r", session.Id, session.Epoch);
            await UntilAsync(() => Contains(controller.Frame!, "TICK STOP"), "fixture_stop");
            await controller.WriteAsync("key RESURRECTED\r", session.Id, session.Epoch);
            await UntilAsync(() => Contains(controller.Frame!, "KEY ACK RESURRECTED"), "restored_keyboard");
        }
        File.AppendAllText(path, $"PASS {controller.OwnerProcessId} {controller.Generation:N} {session.Id:N} " +
            $"{session.ProcessId} {session.StartedUtcTicks} {session.Epoch} {tick}\n");
    }

    private const string Marker = "FIXTURE READY token=A ";
    private static bool HasMarker(TerminalFrame frame) =>
        Contains(frame, Marker) || frame.History.Any(line => line.Contains(Marker, StringComparison.Ordinal));

    private static async Task<bool> MarkerInScrollbackAsync(SessionController controller)
    {
        // Look beyond the rows of the first frame. The marker is produced by the shell,
        // so even an echo of the command that wrote it cannot satisfy this check.
        // A tick can advance the screen before the host pins the first history page.
        // Retry only an expired cursor and never combine pages of different frames.
        for (var attempt = 0; attempt < 4; attempt++)
        {
            var frame = controller.Frame!;
            var skip = frame.History.Length;
            while (skip < TerminalHistoryPage.Capacity)
            {
                var page = await controller.ReadHistoryAsync(frame.Offset, skip);
                if (page is null) return false;
                if (page.Evicted) break;
                if (page.Rows.Any(line => line.Trim() == "AL-SCROLL-SENTINEL")) return true;
                Require(page.First != 0 && page.Rows.Length != 0, $"marker_not_in_history_{page.Total}");
                skip += page.Rows.Length;
            }
            await UntilAsync(() => controller.Frame?.Offset > frame.Offset, "fresh_history_cursor");
        }
        return false;
    }

    private static int Tick(TerminalFrame? frame) => frame is null ? 0 :
        Enumerable.Range(0, frame.Rows).Select(row => TextAt(frame, row).Trim())
            .Select(line => line.StartsWith("TICK ", StringComparison.Ordinal) && int.TryParse(line.AsSpan(5), out var tick)
                ? tick : 0).DefaultIfEmpty().Max();

    private static async Task EndFixtureAsync()
    {
        using var limit = new CancellationTokenSource(Budget);
        var client = await SessionClient.OpenAsync(limit.Token);
        using var host = Process.GetProcessById(client.OwnerProcessId);
        await using (client)
        {
            var sessions = await client.ListAsync(limit.Token);
            if (sessions.Length > 0)
            {
                var attached = await client.AttachAsync(sessions.Single().Id, limit.Token);
                var writer = await client.ClaimAsync(attached.Id, attached.Epoch, limit.Token);
                Require(writer.CanWrite, "fixture_cleanup");
                await client.CloseAsync(writer.Id, writer.Epoch, limit.Token);
            }
        }
        // A detached live PTY keeps this host up. Only an empty host may retire.
        await host.WaitForExitAsync(limit.Token);
    }
}

internal sealed partial class TerminalWindow
{
    internal SessionController ExitProbeController => ActiveController;
    internal void ConfigureProbeDock()
    {
        dockWidth = 340;
        ShowDock(WorkspaceDockView.Sessions);
    }

    internal bool ProbeDockVisible => inspectorDock.IsVisible &&
        rightDock.Current == WorkspaceDockView.Sessions && dockWidth == 340;
}
