using System.Diagnostics;

namespace AL.Desktop;

// Compiled into a private lab image only. Every run opens a fresh Desktop and host.
internal static partial class WindowRecoveryProbe
{
    private const int ScreenCount = 12;

    internal static async Task OpenScreensAsync(TerminalWindow window, TextWriter report)
    {
        Require(Guid.TryParse(Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE"), out var instance) &&
            instance != Guid.Empty, "isolated_instance");
        var context = window.Context;
        var inventory = context.Host;
        await inventory.StartAsync();
        Require(inventory.Connected && inventory.Sessions.Count == 0 && context.Screens.Views.Count == 0,
            "fresh_owner");
        using var desktop = Process.GetCurrentProcess();
        using var host = Process.GetProcessById(inventory.OwnerProcessId);
        var generation = inventory.Generation;
        var opened = new HashSet<Guid>();
        var pids = new HashSet<int>();
        try
        {
            var before = ScreenMemory.Read(desktop, host);
            var clock = Stopwatch.StartNew();
            for (var index = 1; index <= ScreenCount; index++)
            {
                var session = await context.Opener.OpenShellAsync("cmd", Environment.CurrentDirectory)
                    ?? throw new InvalidOperationException($"open_screen_{index}");
                var owner = context.Active.Controller;
                Require(opened.Add(session.Id) && pids.Add(session.ProcessId) &&
                    context.Screens.Views.Count == index && owner.OwnerProcessId == host.Id &&
                    owner.Generation == generation && owner.Current?.Id == session.Id, $"screen_owner_{index}");
                await UntilAsync(() => owner.CanWrite && owner.ActiveWriter?.Id == session.Id &&
                    context.Active.Terminal.CanWrite && owner.Frame is { } frame &&
                    TextAt(frame, frame.CursorRow).TrimEnd().EndsWith('>'), $"screen_prompt_{index}");
            }
            clock.Stop();
            var after = ScreenMemory.Read(desktop, host);
            var panes = context.Panes;
            Require(panes.Layouts.Count == ScreenCount && panes.Views.Count == ScreenCount &&
                context.Screens.Views.All(screen =>
                    panes.Layouts.TryGetValue(screen.ViewId, out var layout) &&
                    layout.Panes.Count == 1 && layout.Panes.Single() is { SessionId: Guid id } leaf &&
                    opened.Contains(id) && panes.Views.TryGetValue(leaf.PaneId, out var view) &&
                    view.Controller.Current is { Exited: false } live && live.Id == id && view.Controller.CanWrite),
                "twelve_live_screens");
            await UntilAsync(() => inventory.Sessions.Count == ScreenCount &&
                opened.SetEquals(inventory.Sessions.Where(x => !x.Exited).Select(x => x.Id)), "inventory_matches");
            report.WriteLine($"READY screens={ScreenCount} shell=cmd elapsed_us={clock.Elapsed.Ticks / 10} " +
                $"width={window.ClientSize.Width} height={window.ClientSize.Height} scale={window.RenderScaling} " +
                $"desktop_private={after.Desktop} host_private={after.Host} " +
                $"desktop_growth={after.Desktop - before.Desktop} host_growth={after.Host - before.Host} " +
                $"desktop_ws={after.DesktopWorking} host_ws={after.HostWorking}");
        }
        finally
        {
            foreach (var pane in context.Panes.Views.Values.ToArray())
                if (pane.Controller.ActiveWriter is { } writer && opened.Contains(writer.Id))
                    await pane.Controller.CloseAsync(writer.Id, writer.Epoch);
        }
        await UntilAsync(() => inventory.Connected && inventory.Generation == generation &&
            inventory.Sessions.Count == 0, "screens_cleanup");
        report.WriteLine("PASS empty_host");
    }

    private readonly record struct ScreenMemory(long Desktop, long Host, long DesktopWorking, long HostWorking)
    {
        internal static ScreenMemory Read(Process desktop, Process host)
        {
            desktop.Refresh();
            host.Refresh();
            return new(desktop.PrivateMemorySize64, host.PrivateMemorySize64, desktop.WorkingSet64, host.WorkingSet64);
        }
    }
}
