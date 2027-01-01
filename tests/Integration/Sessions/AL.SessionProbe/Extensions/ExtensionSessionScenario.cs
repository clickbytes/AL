using System.Diagnostics;
using AL.Extensions;
using AL.Session.Client;
using AL.Session.Contracts;
using static AL.SessionProbe.ExtensionSteps;

namespace AL.SessionProbe;

internal static class ExtensionSessionScenario
{
    internal static async Task<string> CheckSessionScopeAsync(SessionClient client, SessionClient other,
        SessionInfo independent, ExtensionPackage sharedPackage, ExtensionControl sharedRequest, CancellationToken token)
    {
        var (package, request) = await SessionFixtureAsync("fixture-session", token);
        var selected = await client.CreateAsync("cmd", 96, 25, token);
        var writer = client;
        Guid? independentGeneration = null, sharedGeneration = null;
        bool closed = false;
        using var shell = Process.GetProcessById(selected.ProcessId);
        try
        {
            await EchoTerminalAsync(client, selected, "R07-SESSION-SELECTED", token);
            await RejectAsync(() => other.StartSessionExtensionAsync(selected.Id, selected.Epoch, request, token), SessionErrorCodes.NotAttached);
            var observer = await other.AttachAsync(selected.Id, token);
            Require(observer.Id == selected.Id && observer.Epoch == selected.Epoch && !observer.CanWrite, "second client is an observer");
            await RejectAsync(() => other.StartSessionExtensionAsync(selected.Id, observer.Epoch, request, token), SessionErrorCodes.Observer);
            await RejectAsync(() => client.StartSessionExtensionAsync(selected.Id, checked(selected.Epoch + 1), request, token), SessionErrorCodes.StaleEpoch);
            await RejectAsync(() => client.StartExtensionAsync(request, token), SessionErrorCodes.ExtensionPlacementUnavailable);
            await RejectAsync(() => client.StartSessionExtensionAsync(selected.Id, selected.Epoch, sharedRequest, token),
                SessionErrorCodes.ExtensionPlacementUnavailable);
            Require(CountFixtureProcesses(package) == 0 && CountFixtureProcesses(sharedPackage) == 0,
                "denials leave both worker placements dormant");

            var started = await client.StartSessionExtensionAsync(selected.Id, selected.Epoch, request, token);
            var originalGeneration = Generation(started);
            using var original = WorkerProcess(started, package);
            var independentStart = await client.StartSessionExtensionAsync(independent.Id, independent.Epoch, request, token);
            independentGeneration = Generation(independentStart);
            using var independentWorker = WorkerProcess(independentStart, package);
            var sharedStart = await other.StartExtensionAsync(sharedRequest, token);
            sharedGeneration = Generation(sharedStart);
            using var sharedWorker = WorkerProcess(sharedStart, sharedPackage);
            Require(CountFixtureProcesses(package) == 2 && original.Id != independentWorker.Id &&
                originalGeneration != independentGeneration, "distinct sessions own independent workers");

            await SessionStatusAsync(client, selected, originalGeneration, original.Id, token);
            await SessionStatusAsync(client, independent, independentGeneration.Value, independentWorker.Id, token);
            await StatusAsync(other, sharedGeneration.Value, token);
            var budgets = await ExtensionBudgetScenario.CheckPlacementBudgetsAsync(client, selected, originalGeneration, other, sharedGeneration.Value, token);
            await RejectAsync(() => other.InvokeSessionExtensionAsync(selected.Id, observer.Epoch, originalGeneration, "fixture.status", [], token), SessionErrorCodes.Observer);
            await RejectAsync(() => other.StopSessionExtensionAsync(selected.Id, observer.Epoch, originalGeneration, token), SessionErrorCodes.Observer);
            await RejectAsync(() => client.InvokeSessionExtensionAsync(independent.Id, independent.Epoch, originalGeneration, "fixture.status", [], token),
                SessionErrorCodes.ExtensionStale);
            await RejectAsync(() => client.InvokeSessionExtensionAsync(selected.Id, selected.Epoch, sharedGeneration.Value, "fixture.status", [], token),
                SessionErrorCodes.ExtensionStale);
            await RejectAsync(() => other.InvokeExtensionAsync(originalGeneration, "fixture.status", [], token), SessionErrorCodes.ExtensionStale);

            var oldEpoch = selected.Epoch;
            selected = await other.TakeAsync(selected.Id, oldEpoch, token);
            writer = other;
            Require(selected is { CanWrite: true } && selected.Epoch == oldEpoch + 1 && selected.ProcessId == shell.Id,
                "takeover changes writer epoch and preserves selected shell");
            await original.WaitForExitAsync(token);
            Require(!independentWorker.HasExited && !sharedWorker.HasExited && CountFixtureProcesses(package) == 1,
                "takeover reaps only the selected session's worker");
            await RejectAsync(() => client.InvokeSessionExtensionAsync(selected.Id, oldEpoch, originalGeneration, "fixture.status", [], token),
                SessionErrorCodes.StaleEpoch);
            await RejectAsync(() => client.InvokeSessionExtensionAsync(selected.Id, selected.Epoch, originalGeneration, "fixture.status", [], token),
                SessionErrorCodes.Observer);
            await RejectAsync(() => other.InvokeSessionExtensionAsync(selected.Id, selected.Epoch, originalGeneration, "fixture.status", [], token),
                SessionErrorCodes.ExtensionStale);

            var replacementStart = await other.StartSessionExtensionAsync(selected.Id, selected.Epoch, request, token);
            var replacementGeneration = Generation(replacementStart);
            using var replacement = WorkerProcess(replacementStart, package);
            Require(replacementGeneration != originalGeneration && replacementGeneration != independentGeneration,
                "new writer starts a fresh worker generation");
            await SessionStatusAsync(other, selected, replacementGeneration, replacement.Id, token);
            await EchoTerminalAsync(other, selected, "R07-SESSION-TAKEOVER", token);

            await other.CloseAsync(selected.Id, selected.Epoch, token);
            closed = true;
            await replacement.WaitForExitAsync(token);
            await shell.WaitForExitAsync(token);
            await RejectAsync(() => other.InvokeSessionExtensionAsync(selected.Id, selected.Epoch, replacementGeneration, "fixture.status", [], token),
                SessionErrorCodes.SessionMissing);
            await SessionStatusAsync(client, independent, independentGeneration.Value, independentWorker.Id, token);
            await StatusAsync(other, sharedGeneration.Value, token);
            await EchoTerminalAsync(client, independent, "R07-SESSION-INDEPENDENT", token);
            Require((await client.ListAsync(token)).Single().ProcessId == independent.ProcessId && CountFixtureProcesses(package) == 1,
                "close reaps selected shell and worker, leaving other terminal and both unrelated workers alive");

            await client.StopSessionExtensionAsync(independent.Id, independent.Epoch, independentGeneration.Value, token);
            independentGeneration = null;
            await independentWorker.WaitForExitAsync(token);
            await other.StopExtensionAsync(sharedGeneration.Value, token);
            sharedGeneration = null;
            await sharedWorker.WaitForExitAsync(token);
            Require(CountFixtureProcesses(package) == 0, "per-session fixture workers all exited after cleanup");
            return $"session_placement=true session_observer_denied=true session_cross_scope=true session_cross_client=true " +
                $"session_take_reaped={original.Id} session_close_reaped={replacement.Id} session_untouched_worker={independentWorker.Id} {budgets}";
        }
        finally
        {
            using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            if (!closed) await writer.CloseAsync(selected.Id, selected.Epoch, cleanup.Token);
            if (independentGeneration is { } scoped)
                await client.StopSessionExtensionAsync(independent.Id, independent.Epoch, scoped, cleanup.Token);
            if (sharedGeneration is { } shared)
                await other.StopExtensionAsync(shared, cleanup.Token);
        }
    }

    private static async Task<(ExtensionPackage Package, ExtensionControl Request)> SessionFixtureAsync(string name, CancellationToken token)
    {
        var root = Path.Combine(AppContext.BaseDirectory, "extensions", name);
        var package = await Task.Run(() => ExtensionPackage.Read(root), token);
        Require(package.Registration.Placement == ExtensionPlacementKind.PerSession && CountFixtureProcesses(package) == 0,
            "per-session package starts dormant");
        return (package, new ExtensionControl(package.Root, package.ManifestSha256, package.ExecutableSha256,
            package.Registration.RequestedPermissions.ToArray()));
    }

    internal static async Task<string> CheckSessionExitDuringHandshakeAsync(SessionClient client, SessionClient other,
        SessionInfo independent, CancellationToken token)
    {
        var (package, request) = await SessionFixtureAsync("fixture-session-delayed", token);
        var session = await client.CreateAsync("cmd", 96, 25, token);
        using var shell = Process.GetProcessById(session.ProcessId);
        var terminated = false;
        try
        {
            await EchoTerminalAsync(client, session, "R07-SESSION-RACE-READY", token);
            var start = client.StartSessionExtensionAsync(session.Id, session.Epoch, request, token);
            using var worker = await WaitForFixtureProcessAsync(package, start, token);
            Require(!start.IsCompleted && !worker.HasExited && !shell.HasExited &&
                shell.StartTime.ToUniversalTime().Ticks == session.StartedUtcTicks &&
                string.Equals(shell.MainModule?.FileName, Path.Combine(Environment.SystemDirectory, "cmd.exe"),
                    StringComparison.OrdinalIgnoreCase), "disposable CMD and worker observed before handshake completed");
            shell.Kill();
            terminated = true;
            await shell.WaitForExitAsync(token);

            string startOutcome;
            try
            {
                var accepted = await start;
                Require(accepted.ProcessId == worker.Id && Generation(accepted) != Guid.Empty, "completed start identified the observed worker");
                startOutcome = "completed";
            }
            catch (InvalidOperationException failure) when (failure.Message is SessionErrorCodes.SessionClosed or SessionErrorCodes.SessionExited or SessionErrorCodes.SessionMissing)
            {
                startOutcome = failure.Message;
            }
            await worker.WaitForExitAsync(token);
            while ((await other.ListAsync(token)).Any(item => item.Id == session.Id)) await Task.Delay(25, token);
            Require(CountFixtureProcesses(package) == 0 && (await other.ListAsync(token)).Single().ProcessId == independent.ProcessId,
                "owner reaped delayed fixture and retained unrelated terminal");
            await EchoTerminalAsync(client, independent, "R07-SESSION-RACE-UNRELATED", token);
            return $"session_exit_during_handshake=true session_delayed_start={startOutcome} session_delayed_reaped={worker.Id}";
        }
        finally
        {
            if (!terminated)
            {
                using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                await client.CloseAsync(session.Id, session.Epoch, cleanup.Token);
            }
        }
    }

    private static async Task<Process> WaitForFixtureProcessAsync(ExtensionPackage package, Task<ExtensionControlResult> start,
        CancellationToken token)
    {
        var path = package.Registration.ExecutablePath;
        while (true)
        {
            token.ThrowIfCancellationRequested();
            if (start.IsCompleted)
            {
                await start;
                throw new InvalidOperationException("Delayed fixture start finished before its worker was observed.");
            }
            Process? found = null;
            foreach (var candidate in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(path)))
            {
                try
                {
                    if (found is null && string.Equals(candidate.MainModule?.FileName, path, StringComparison.OrdinalIgnoreCase))
                        found = candidate;
                }
                catch (Exception failure) when (failure is InvalidOperationException or System.ComponentModel.Win32Exception) { }
                finally { if (candidate != found) candidate.Dispose(); }
            }
            if (found is not null) return found;
            await Task.Delay(20, token);
        }
    }

    private static async Task SessionStatusAsync(SessionClient client, SessionInfo session, Guid generation,
        int workerProcessId, CancellationToken token)
    {
        var result = await client.InvokeSessionExtensionAsync(session.Id, session.Epoch, generation, "fixture.status", [], token);
        Require(result.Generation == generation && result.ProcessId == workerProcessId && result.Payload is { } bytes &&
            bytes.AsSpan().SequenceEqual("ready"u8), "expected worker responds for the selected session and lease");
    }
}
