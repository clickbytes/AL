using System.Diagnostics;
using AL.Session.Client;
using AL.Session.Contracts;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;

namespace AL.Desktop;

// Linked into a private copy of Desktop alongside the two WindowRecovery probes.
internal static partial class WindowRecoveryProbe
{
    internal static Window Soak(IClassicDesktopStyleApplicationLifetime lifetime, string path,
        string step, int seconds, int terminals)
    {
        Require(Guid.TryParse(Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE"), out var instance) &&
            instance != Guid.Empty, "isolated_instance");
        Require(step is "start" or "resume" or "cleanup" && seconds is >= 6 and <= 600 &&
            terminals is >= 2 and <= 16, "soak_parameters");
        lifetime.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        Avalonia.Controls.Window.ShowActivatedProperty.OverrideDefaultValue<TerminalWindow>(false);
        Avalonia.Controls.Window.ShowInTaskbarProperty.OverrideDefaultValue<TerminalWindow>(false);
        // A fully transparent window can suppress the render pass and the Drawn callback.
        // Leave the probe visible on the disposable desktop, without activating it.
        var launcher = step == "resume" ? TerminalWindow.StartupWindow() :
            new TerminalWindow(diagnostic: true) { ShowsHomeWithoutScreen = true };
        launcher.Opened += async (_, _) =>
        {
            using var log = new StreamWriter(path, append: false) { AutoFlush = true };
            try
            {
                if (step == "cleanup") await CleanupSoakAsync();
                else
                {
                    var shell = Environment.GetEnvironmentVariable("AL_SOAK_SHELL") ?? "cmd";
                    Require(shell is "cmd" or "powershell", "shell");
                    var window = await SoakWindowAsync(lifetime, launcher, step, shell);
                    Require(window.ActiveController.Current?.Shell == shell, "wrong_shell");
                    await ExerciseSoakAsync(window, seconds, terminals, log);
                }
                log.WriteLine("PASS");
                Environment.Exit(0); // Deliberate abrupt exit. No final save or handoff.
            }
            catch (Exception failure)
            {
                // Draw timeouts include screen text. Log only known stage labels.
                var detail = failure.Message is "input" or "fixture" or "saved" or "restored_writer" or
                    "split_ready" or "sibling_survived" or "one_live_shell" or "wrong_shell" or "fresh_owner"
                    or "observer_cannot_write" or "owner" or "snapshot" ? failure.Message : "probe";
                log.WriteLine($"FAIL {detail} {failure.GetType().Name} {failure.StackTrace}");
                Environment.Exit(1);
            }
        };
        return launcher;
    }

    private static async Task<TerminalWindow> SoakWindowAsync(IClassicDesktopStyleApplicationLifetime lifetime,
        TerminalWindow launcher, string step, string shell)
    {
        if (step == "start")
        {
            var controller = await OpenProbePaneAsync(launcher, shell);
            await controller.WriteAsync(".\\TerminalFixture.exe A\r", controller.ActiveWriter!.Value);
            await UntilAsync(() => controller.Frame is { } frame && HasMarker(frame), "fixture");
            await UntilAsync(() => WorkspaceStorage.Open().Latest(launcher.Workspace.Id) is not null, "saved");
            return launcher;
        }
        TerminalWindow? Restored() => lifetime.Windows.OfType<TerminalWindow>()
            .FirstOrDefault(w => w != launcher && w.IsVisible);
        await UntilAsync(() => Restored()?.ActiveController is { CanWrite: true }, "restored_writer");
        return Restored()!;
    }

    private static async Task ExerciseSoakAsync(TerminalWindow window, int seconds, int terminals, TextWriter log)
    {
        var primary = window.Terminal;
        var controller = window.ActiveController;
        var original = controller.Current!;
        await window.PaneUi.SplitWorkspaceAsync(WorkspaceAxis.Horizontal);
        await UntilAsync(() => window.Context.Panes.ActiveLayout?.Panes.Count == 2 && window.Terminal != primary &&
            window.Terminal.CanWrite, "split_ready");
        await Send(window.Terminal, "exit");
        await UntilAsync(() => window.Context.Panes.ActiveLayout?.Panes.Count == 1 && window.Terminal == primary &&
            controller.Current?.Id == original.Id && controller.CanWrite, "sibling_survived");
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(seconds + 45));
        var token = limit.Token;
        await using var observer = await SessionClient.OpenAsync(token);
        var owner = controller.Current!;
        var peer = await observer.AttachAsync(owner.Id, token);
        Require(!peer.CanWrite && peer.Epoch == owner.Epoch && observer.Generation == controller.Generation &&
            observer.OwnerProcessId == controller.OwnerProcessId, "observer_cannot_write");
        log.WriteLine($"LIVE {observer.OwnerProcessId} {observer.OwnerStartedUtcTicks} {observer.Generation:N} " +
            $"{owner.Id:N} {owner.ProcessId} {owner.StartedUtcTicks} {owner.Epoch}");
        var writers = new List<(SessionClient Client, SessionInfo Session)>();
        try
        {
            for (var index = 1; index < terminals; index++)
            {
                var client = await SessionClient.OpenAsync(token);
                try
                {
                    Require(client.Generation == observer.Generation, "background_host");
                    writers.Add((client, await client.CreateAsync("cmd", 90, 24, token)));
                }
                catch { await client.DisposeAsync(); throw; }
            }
            var idle = Math.Min(30, seconds / 3);
            var timer = Stopwatch.StartNew();
            var next = 0;
            while (next < seconds)
            {
                var delay = TimeSpan.FromSeconds(next) - timer.Elapsed;
                if (delay > TimeSpan.Zero) await Task.Delay(delay, token);
                var active = next < seconds - idle;
                if (active)
                {
                    var nonce = Guid.NewGuid().ToString("N")[..12];
                    var background = Task.WhenAll(writers.Select(item =>
                        BackgroundEchoAsync(item.Client, item.Session, nonce, token)));
                    var paint = DesktopProbe.DrawAsync(primary, frame => Contains(frame, "KEY ACK " + nonce),
                        () => Send(primary, "key " + nonce), Budget);
                    try { await Task.WhenAll(background, paint); }
                    catch
                    {
                        var ack = controller.Frame is { } frame && Contains(frame, "KEY ACK " + nonce);
                        log.WriteLine($"INTERACTION step={next} ack={ack} draw={paint.Status} workers={background.Status}");
                        throw;
                    }
                    var sample = await paint;
                    log.WriteLine(FormattableString.Invariant($"DRAW {next} {sample.Milliseconds:F3}"));
                }
                Require(controller.Current?.Id == owner.Id && controller.CanWrite &&
                    controller.Current.Epoch == owner.Epoch && controller.Generation == observer.Generation, "owner");
                if (next % 5 == 0 || next == seconds - idle || next == seconds - 1)
                {
                    var phase = active ? "active" : "idle";
                    Sample(log, phase, "desktop", Environment.ProcessId);
                    Sample(log, phase, "host", observer.OwnerProcessId, observer.OwnerStartedUtcTicks);
                    Sample(log, phase, "shell", owner.ProcessId, owner.StartedUtcTicks);
                    foreach (var (_, session) in writers)
                        Sample(log, phase, "worker", session.ProcessId, session.StartedUtcTicks);
                }
                next = Math.Max(next + 1, (int)timer.Elapsed.TotalSeconds);
            }
            var remainder = TimeSpan.FromSeconds(seconds) - timer.Elapsed;
            if (remainder > TimeSpan.Zero) await Task.Delay(remainder, token);
        }
        finally
        {
            foreach (var (client, session) in writers)
            {
                await using (client) await client.CloseAsync(session.Id, session.Epoch, token);
            }
        }
        await UntilAsync(() => window.Controller.Sessions.Count == 1, "one_live_shell");
        Require(WorkspaceStorage.Open().Latest(window.Workspace.Id) is not null, "snapshot");
    }

    private static async Task BackgroundEchoAsync(SessionClient client, SessionInfo session, string nonce,
        CancellationToken token)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(Budget);
        await client.WriteAsync(session.Id, session.Epoch, $"@echo SOAK-{nonce}\r", limit.Token);
        long offset = -1;
        while (true)
        {
            var response = await client.ReadAsync(session.Id, offset, limit.Token);
            if (response.Frame is not { } frame) continue;
            if (Enumerable.Range(0, frame.Rows).Any(row => TextAt(frame, row).Trim() == "SOAK-" + nonce)) return;
            offset = frame.Offset;
        }
    }

    private static void Sample(TextWriter log, string phase, string role, int pid, long? birth = null)
    {
        using var process = Process.GetProcessById(pid);
        var started = process.StartTime.ToUniversalTime().Ticks;
        Require(birth is null || started == birth, "process_replaced");
        log.WriteLine($"SAMPLE {DateTime.UtcNow.Ticks} {phase} {role} {pid} {started} " +
            $"{process.PrivateMemorySize64} {process.WorkingSet64} {process.HandleCount} {process.Threads.Count}");
    }

    private static async Task CleanupSoakAsync()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var token = limit.Token;
        var client = await SessionClient.OpenAsync(token);
        using var host = Process.GetProcessById(client.OwnerProcessId);
        await using (client)
        {
            foreach (var item in await client.ListAsync(token))
            {
                var view = await client.AttachAsync(item.Id, token);
                var writer = view.CanWrite ? view : await client.ClaimAsync(view.Id, view.Epoch, token);
                Require(writer.CanWrite, "cleanup_owner");
                await client.CloseAsync(writer.Id, writer.Epoch, token);
            }
        }
        await host.WaitForExitAsync(token);
    }
}
