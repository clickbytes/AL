using System.Diagnostics;
using AL.Extensions;
using AL.Session.Client;
using AL.Session.Contracts;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;

namespace AL.Desktop;

internal static partial class ExtensionProbe
{
    internal static Window Window(IClassicDesktopStyleApplicationLifetime lifetime, string path)
    {
        lifetime.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var window = new Window { Width = 260, Height = 120, ShowInTaskbar = false, ShowActivated = false };
        var exitCode = 1;
        window.Closed += (_, _) => lifetime.Shutdown(exitCode);
        window.Opened += async (_, _) =>
        {
            string report;
            try
            {
                report = await RunAsync();
                exitCode = 0;
            }
            catch (Exception failure) { report = $"FAIL {failure}"; }
            try
            {
                using var output = new StreamWriter(new FileStream(path, FileMode.CreateNew));
                await output.WriteLineAsync(report);
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException) { exitCode = 1; }
            finally { window.Close(); }
        };
        return window;
    }

    private static async Task<string> RunAsync()
    {
        Require(Guid.TryParse(Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE"), out var instance) &&
            instance != Guid.Empty && File.Exists(Path.Combine(AppContext.BaseDirectory, "AL.SessionProbe.exe")) &&
            File.Exists(Path.Combine(AppContext.BaseDirectory, "TerminalFixture.exe")), "isolated lab bundle");
        var root = Path.Combine(AppContext.BaseDirectory, "extensions", "fixture");
        var package = await Task.Run(() => ExtensionPackage.Read(root));
        Require(package.Registration is { Id: "fixture.worker", State: ExtensionState.Dormant } &&
            Path.GetFileName(package.Registration.ExecutablePath) == "ExternalWorkerFixture.exe" &&
            CountFixtureProcesses(package) == 0, "manifest read leaves worker dormant");

        using var budget = new CancellationTokenSource(TimeSpan.FromSeconds(40));
        var token = budget.Token;
        await using var client = await SessionClient.OpenAsync(token);
        await using var other = await SessionClient.OpenAsync(token);
        Require(client.Generation == other.Generation && await client.SupportsExtensionsAsync(token) &&
            await other.SupportsExtensionsAsync(token) && (await client.ListAsync(token)).Length == 0 &&
            CountFixtureProcesses(package) == 0, "capability check leaves worker dormant");
        var terminal = await client.CreateAsync("cmd", 96, 25, token);
        Guid? active = null;
        Exception? probeFailure = null;
        try
        {
            await EchoTerminalAsync(client, terminal, "R07-TERMINAL-BEFORE", token);
            var request = new ExtensionControl(package.Root, package.ManifestSha256, package.ExecutableSha256,
                package.Registration.RequestedPermissions.ToArray());
            await RejectAsync(() => client.StartExtensionAsync(request with { Permissions = [] }, token),
                "extension_permission_denied");
            var hash = package.ExecutableSha256;
            var wrongHash = (hash[0] == '0' ? "1" : "0") + hash[1..];
            await RejectAsync(() => client.StartExtensionAsync(request with { ExecutableSha256 = wrongHash }, token),
                "extension_changed");
            Require(CountFixtureProcesses(package) == 0, "denied activation leaves no worker");

            var incompatible = await CheckIncompatibleWorkerAsync(client, token);
            await EchoTerminalAsync(client, terminal, "R07-TERMINAL-HANDSHAKE", token);

            var first = await client.StartExtensionAsync(request, token);
            active = Generation(first);
            var recoverBackoffs = 0;
            using var crashed = WorkerProcess(first, package);
            await RejectAsync(() => other.InvokeExtensionAsync(active.Value, "fixture.status", [], token),
                "extension_stale");
            await RejectAsync(() => client.InvokeExtensionAsync(active.Value, "fixture.unlisted", [], token),
                "extension_capability_denied");
            var sample = Enumerable.Range(0, 1024).Select(index => (byte)(index % 256)).ToArray();
            var echo = await client.InvokeExtensionAsync(active.Value, "fixture.echo", sample, token);
            Require(echo.Generation == active && echo.ProcessId == first.ProcessId &&
                echo.Payload is { } echoed && echoed.SequenceEqual(sample), "binary frame round trip");
            await StatusAsync(client, active.Value, token);
            await RejectAsync(() => client.InvokeExtensionAsync(active.Value, "fixture.crash", [], token),
                "extension_outcome_unknown");
            await crashed.WaitForExitAsync(token);
            await RejectAsync(() => client.InvokeExtensionAsync(active.Value, "fixture.status", [], token), "extension_stale");

            var second = await RecoverWorkerAsync();
            var secondGeneration = Generation(second);
            Require(secondGeneration != active, "explicit recovery gets a fresh generation");
            active = secondGeneration;
            using var timedOut = WorkerProcess(second, package);
            await StatusAsync(client, secondGeneration, token);
            await RejectAsync(() => client.InvokeExtensionAsync(secondGeneration, "fixture.stall", [], token),
                "extension_outcome_unknown");
            await timedOut.WaitForExitAsync(token);
            await RejectAsync(() => client.StopExtensionAsync(secondGeneration, token), "extension_stale");

            var third = await RecoverWorkerAsync();
            var thirdGeneration = Generation(third);
            Require(thirdGeneration != first.Generation && thirdGeneration != secondGeneration, "fresh generation after timeout");
            active = thirdGeneration;
            using var blocked = WorkerProcess(third, package);
            await StatusAsync(client, thirdGeneration, token);
            var pressure = await CheckBackpressureAsync(client, other, thirdGeneration, blocked, token);
            await RejectAsync(() => client.StopExtensionAsync(thirdGeneration, token), "extension_stale");

            var fourth = await RecoverWorkerAsync();
            var fourthGeneration = Generation(fourth);
            Require(fourthGeneration != first.Generation && fourthGeneration != secondGeneration &&
                fourthGeneration != thirdGeneration, "fresh generation after blocked consumer");
            active = fourthGeneration;
            using var drained = WorkerProcess(fourth, package);
            await StatusAsync(client, fourthGeneration, token);
            var stopped = await client.StopExtensionAsync(fourthGeneration, token);
            Require(stopped.Version == 1, "drain acknowledged");
            await drained.WaitForExitAsync(token);
            await RejectAsync(() => client.InvokeExtensionAsync(fourthGeneration, "fixture.status", [], token),
                "extension_stale");
            active = null;

            var capacity = await CheckCapacityAsync(package, request, token);
            var sessionScope = await CheckSessionScopeAsync(client, other, terminal, package, request, token);
            var sessionRace = await CheckSessionExitDuringHandshakeAsync(client, other, terminal, token);
            var providerSession = await CheckProviderSessionAsync(client, other, terminal, request, token);
            await EchoTerminalAsync(client, terminal, "R07-TERMINAL-AFTER", token);
            Require(CountFixtureProcesses(package) == 0 && (await client.ListAsync(token)).Single().ProcessId == terminal.ProcessId,
                "worker reaped and terminal keeps original PID");
            return $"PASS dormant=true permissions=true fingerprint=true binary_bytes={sample.Length} second_client_stale=true " +
                $"crash_unknown=true timeout_unknown=true explicit_new_generations=true drain=true " +
                $"terminal_live={terminal.ProcessId} clean=true restart_backoff_replies={recoverBackoffs} " +
                $"{incompatible} {pressure} {capacity} {sessionScope} {sessionRace} {providerSession}";

            async Task<ExtensionControlResult> RecoverWorkerAsync()
            {
                while (true)
                {
                    try { return await client.StartExtensionAsync(request, token); }
                    catch (InvalidOperationException failure) when (failure.Message == "extension_restart_backoff")
                    {
                        recoverBackoffs++;
                        await Task.Delay(50, token);
                    }
                }
            }
        }
        catch (Exception failure)
        {
            probeFailure = failure;
            throw;
        }
        finally
        {
            try
            {
                using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                if (active is { } generation)
                {
                    try { await client.StopExtensionAsync(generation, cleanup.Token); }
                    catch (InvalidOperationException failure) when (failure.Message is "extension_stale" or "extension_drain_failed") { }
                }
                await client.CloseAsync(terminal.Id, terminal.Epoch, cleanup.Token);
                Require((await client.ListAsync(cleanup.Token)).Length == 0, "isolated terminal cleaned up");
            }
            catch (Exception cleanupFailure) when (probeFailure is not null)
            {
                throw new AggregateException(probeFailure, cleanupFailure);
            }
        }
    }

    private static async Task<string> CheckCapacityAsync(ExtensionPackage package, ExtensionControl request,
        CancellationToken token)
    {
        const int slots = 4;
        var clients = new List<SessionClient>();
        var processes = new List<Process>();
        try
        {
            for (var index = 0; index <= slots; index++)
                clients.Add(await SessionClient.OpenAsync(token));

            var active = await Task.WhenAll(clients.Take(slots).Select(client => client.StartExtensionAsync(request, token)));
            processes.AddRange(active.Select(result => WorkerProcess(result, package)));
            Require(processes.Select(process => process.Id).Distinct().Count() == slots &&
                CountFixtureProcesses(package) == slots, "four independent workers admitted");
            await RejectAsync(() => clients[slots].StartExtensionAsync(request, token), "extension_capacity");

            await clients[0].DisposeAsync();
            await processes[0].WaitForExitAsync(token);
            await StatusAsync(clients[1], Generation(active[1]), token);

            ExtensionControlResult replacement;
            while (true)
            {
                try
                {
                    replacement = await clients[slots].StartExtensionAsync(request, token);
                    break;
                }
                catch (InvalidOperationException failure) when (failure.Message == "extension_capacity")
                {
                    await Task.Delay(20, token);
                }
            }
            processes.Add(WorkerProcess(replacement, package));
            await StatusAsync(clients[slots], Generation(replacement), token);
            Require(CountFixtureProcesses(package) == slots, "disconnect returned exactly one slot");

            return $"worker_slots={slots} excess_denied=true disconnect_reaped=true slot_reused=true";
        }
        finally
        {
            foreach (var client in clients)
                await client.DisposeAsync();
            try
            {
                using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                foreach (var process in processes)
                    await process.WaitForExitAsync(cleanup.Token);
            }
            finally
            {
                foreach (var process in processes)
                    process.Dispose();
            }
        }
    }

    private static async Task<string> CheckIncompatibleWorkerAsync(SessionClient client, CancellationToken token)
    {
        const int rejectedStarts = 5;
        var root = Path.Combine(AppContext.BaseDirectory, "extensions", "fixture-incompatible");
        var package = await Task.Run(() => ExtensionPackage.Read(root), token);
        var request = new ExtensionControl(package.Root, package.ManifestSha256, package.ExecutableSha256,
            package.Registration.RequestedPermissions.ToArray());
        Require(CountFixtureProcesses(package) == 0, "incompatible fixture starts dormant");
        for (var attempt = 0; attempt < rejectedStarts; attempt++)
        {
            await RejectAsync(() => client.StartExtensionAsync(request, token), "extension_handshake_failed");
            Require(CountFixtureProcesses(package) == 0, "host reaped incompatible worker after handshake");
        }
        // Five failed starts exceed the host's four slots if a rejected handshake leaks one.
        return $"incompatible_handshakes_rejected={rejectedStarts} incompatible_workers_reaped=true";
    }

    private static async Task<string> CheckBackpressureAsync(SessionClient client, SessionClient other,
        Guid generation, Process worker, CancellationToken token)
    {
        const int frameBytes = ExtensionProtocol.MaximumBinaryBytes;
        await RejectAsync(() => client.InvokeExtensionAsync(generation, "fixture.echo", new byte[frameBytes + 1], token),
            "invalid_extension_request");

        var independent = await other.CreateAsync("cmd", 96, 25, token);
        try
        {
            await EchoTerminalAsync(other, independent, "R07-PRESSURE-BEFORE", token);
            var pause = await client.InvokeExtensionAsync(generation, "fixture.pause-read", [], token);
            Require(pause.Payload is { } paused && paused.AsSpan().SequenceEqual("paused"u8),
                "worker acknowledged stopping input reads");

            using var owner = Process.GetProcessById(client.OwnerProcessId);
            var baseline = owner.PrivateMemorySize64;
            var peak = baseline;
            var watch = Stopwatch.StartNew();
            var saturated = RejectAsync(() =>
                client.InvokeExtensionAsync(generation, "fixture.echo", new byte[frameBytes], token),
                "extension_outcome_unknown");

            using var terminalDeadline = CancellationTokenSource.CreateLinkedTokenSource(token);
            terminalDeadline.CancelAfter(TimeSpan.FromSeconds(3));
            var terminalMs = 0L;
            var during = ObserveTerminalAsync();
            while (!saturated.IsCompleted)
            {
                owner.Refresh();
                peak = Math.Max(peak, owner.PrivateMemorySize64);
                if (during.IsCompleted) await during;
                await Task.WhenAny(saturated, Task.Delay(50, token));
                token.ThrowIfCancellationRequested();
            }
            await during;
            await saturated;
            var deadlineMs = watch.ElapsedMilliseconds;
            Require(deadlineMs is >= 3000 and < 8000,
                "unread frame hit the worker deadline and was cleaned up");
            await worker.WaitForExitAsync(token);
            Require(peak - baseline <= 16 * 1024 * 1024, "host private memory stayed within the probe budget");
            await EchoTerminalAsync(other, independent, "R07-PRESSURE-AFTER", token);

            return $"unread_frame_bytes={frameBytes} deadline_ms={deadlineMs} " +
                $"terminal_during_ms={terminalMs} owner_sampled_private_growth_bytes={peak - baseline} oversized_rejected=true";

            async Task ObserveTerminalAsync()
            {
                await Task.Delay(150, terminalDeadline.Token);
                Require(!saturated.IsCompleted && !worker.HasExited,
                    "worker remains alive with an outstanding frame");
                await EchoTerminalAsync(other, independent, "R07-PRESSURE-DURING", terminalDeadline.Token);
                terminalMs = watch.ElapsedMilliseconds;
                Require(!saturated.IsCompleted, "independent terminal answered with the frame still outstanding");
            }
        }
        finally
        {
            using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await other.CloseAsync(independent.Id, independent.Epoch, cleanup.Token);
        }
    }

    private static Guid Generation(ExtensionControlResult result) =>
        result is { Version: 1, Generation: { } generation, ProcessId: > 0 } && generation != Guid.Empty
            ? generation : throw new InvalidOperationException("No valid worker identity.");

    private static Process WorkerProcess(ExtensionControlResult result, ExtensionPackage package)
    {
        var process = Process.GetProcessById(result.ProcessId!.Value);
        try
        {
            Require(string.Equals(process.MainModule?.FileName, package.Registration.ExecutablePath,
                StringComparison.OrdinalIgnoreCase), "expected fixture process image");
            return process;
        }
        catch { process.Dispose(); throw; }
    }

    private static int CountFixtureProcesses(ExtensionPackage package)
    {
        var exact = 0;
        foreach (var process in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(package.Registration.ExecutablePath)))
        {
            using (process)
            {
                try
                {
                    if (string.Equals(process.MainModule?.FileName, package.Registration.ExecutablePath,
                        StringComparison.OrdinalIgnoreCase)) exact++;
                }
                catch (Exception failure) when (failure is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            }
        }
        return exact;
    }

    private static async Task StatusAsync(SessionClient client, Guid generation, CancellationToken token)
    {
        var status = await client.InvokeExtensionAsync(generation, "fixture.status", [], token);
        Require(status.Generation == generation && status.Payload is { } bytes &&
            bytes.AsSpan().SequenceEqual("ready"u8), "stateless read-only query");
    }

    private static async Task EchoTerminalAsync(SessionClient client, SessionInfo terminal, string marker,
        CancellationToken token)
    {
        await client.WriteAsync(terminal.Id, terminal.Epoch, $"echo {marker}\r", token);
        try
        {
            while (true)
            {
                var view = await client.ReadAsync(terminal.Id, -1, token);
                if (view.Frame?.Runs.GroupBy(run => run.Row).Any(row => string.Concat(row.OrderBy(run => run.Column)
                    .Select(run => run.Text)).Trim() == marker) == true) return;
                await Task.Delay(25, token);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw new TimeoutException($"No terminal response for {marker}.");
        }
    }

    private static async Task RejectAsync(Func<Task> action, string error)
    {
        try { await action(); }
        catch (InvalidOperationException failure)
        {
            if (failure.Message == error) return;
            throw new InvalidOperationException($"Expected {error}, received {failure.Message}.", failure);
        }
        throw new InvalidOperationException($"Expected {error}.");
    }

    private static void Require(bool condition, string checkpoint)
    {
        if (!condition) throw new InvalidOperationException(checkpoint);
    }
}
