using System.Collections.Concurrent;
using AL.Extensions;
using AL.Session.Contracts;
using AL.Session.Transport;
using AL.Terminal;

namespace AL.SessionHost;

internal sealed partial class ExtensionWorkers(TimeProvider? timeProvider = null)
{
    private sealed record Worker(ExtensionRegistration Registration, ExtensionWorkerProcess Process,
        Guid Generation, HashSet<string> Grants, Guid Client, long Epoch, long ActivatedAt);

    private readonly ConcurrentDictionary<ExtensionWorkerScope, Worker> workers = new();
    private readonly SemaphoreSlim capacity = new(4, 4);
    private readonly TimeProvider clock = timeProvider ?? TimeProvider.System;
    private readonly ExtensionRestartBackoff restart = new(timeProvider ?? TimeProvider.System);

    internal Task<Reply> HandleAsync(Request request, Reply reply, CancellationToken ct) => request.Op switch
    {
        "extensions.capabilities" => Task.FromResult(reply with { Extension = new ExtensionControlResult(1) }),
        "extensions.start" => StartAsync(request, reply, ct),
        "extensions.call" => InvokeAsync(request, reply, ct),
        "extensions.stop" => StopAsync(request, reply, ct),
        _ => Task.FromResult(reply with { Error = "unknown_op" })
    };

    internal Task DisconnectAsync(Guid client) => RetireAsync(new(client, PerSession: false));

    internal async Task RetireSessionAsync(Guid session)
    {
        try { await RetireAsync(new(session, PerSession: true)); }
        catch (Exception failure) when (failure is IOException or TimeoutException or System.ComponentModel.Win32Exception)
        {
            // The process owner closes its kill-on-close job before waiting for exit.
            // A failed exit check must not stop reaping unrelated terminals.
            Console.Error.WriteLine("extension_retirement_unconfirmed");
        }
    }

    private async Task RetireAsync(ExtensionWorkerScope scope)
    {
        try { await RemoveWorkerAsync(scope); }
        finally { restart.Clear(scope); }
    }

    private async Task RemoveWorkerAsync(ExtensionWorkerScope scope, bool failed = false)
    {
        if (!workers.TryRemove(scope, out var worker)) return;
        var detectedAt = failed ? clock.GetTimestamp() : 0;
        try { await worker.Process.DisposeAsync(); }
        finally
        {
            if (failed) restart.RecordFailure(scope, worker.ActivatedAt, detectedAt);
            capacity.Release();
        }
    }

    private static ExtensionWorkerScope Scope(Request request) => request.Session == Guid.Empty
        ? new(request.Client, PerSession: false) : new(request.Session, PerSession: true);

    private async Task<Reply> StartAsync(Request command, Reply reply, CancellationToken ct)
    {
        var scope = Scope(command);
        var request = command.Extension!;
        if (workers.TryGetValue(scope, out var existing))
        {
            if (!existing.Process.HasExited) return reply with { Error = "extension_active" };
            await RemoveWorkerAsync(scope, failed: true);
        }
        if (restart.IsBlocked(scope)) return reply with { Error = "extension_restart_backoff" };
        if (!capacity.Wait(0)) return reply with { Error = "extension_capacity" };
        ExtensionWorkerProcess? process = null;
        bool published = false;
        try
        {
            using var guard = ExtensionPackage.Open(request.PackageRoot!);
            var package = guard.Package;
            var registration = package.Registration;
            if (package.ManifestSha256 != request.ManifestSha256 || package.ExecutableSha256 != request.ExecutableSha256)
                return reply with { Error = "extension_changed" };
            if (registration.Placement != (scope.PerSession ? ExtensionPlacementKind.PerSession : ExtensionPlacementKind.SharedWorker))
                return reply with { Error = "extension_placement_unavailable" };
            var permissions = request.Permissions!;
            var grants = permissions.ToHashSet(StringComparer.Ordinal);
            if (grants.Count != permissions.Length ||
                !grants.SetEquals(registration.RequestedPermissions))
                return reply with { Error = "extension_permission_denied" };
            ct.ThrowIfCancellationRequested();
            var limits = registration.RequestedLimits;
            process = ExtensionWorkerProcess.Start(registration.ExecutablePath, package.Root,
                limits.CpuBasisPoints, limits.MemoryBytes, limits.Processes);
            var worker = new Worker(registration, process, Guid.NewGuid(), grants, command.Client, command.Epoch, ActivatedAt: 0);
            using var deadline = Deadline(ct);
            await ExtensionProtocol.WriteAsync(process.Input, Message(worker, ExtensionMessageKind.Hello),
                cancellation: deadline.Token);
            var hello = await ExtensionProtocol.ReadAsync(process.Output, deadline.Token);
            if (!Matches(worker, hello.Message, ExtensionMessageKind.HelloAck) || hello.Binary.Length != 0)
                return reply with { Error = "extension_handshake_failed" };
            published = workers.TryAdd(scope, worker with { ActivatedAt = clock.GetTimestamp() });
            return published
                ? reply with { Extension = new ExtensionControlResult(1, worker.Generation, process.ProcessId) }
                : reply with { Error = "extension_active" };
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return reply with { Error = "extension_handshake_timeout" };
        }
        catch (Exception failure) when (failure is IOException or InvalidDataException or ArgumentException or InvalidOperationException or
            FormatException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or NotSupportedException)
        {
            return reply with { Error = process is null ? "extension_start_failed" : "extension_handshake_failed" };
        }
        finally
        {
            if (!published)
            {
                try { if (process is not null) await process.DisposeAsync(); }
                finally { capacity.Release(); }
            }
        }
    }

    private static CancellationTokenSource Deadline(CancellationToken ct)
    {
        var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(4));
        return deadline;
    }

    private static ExtensionMessage Message(Worker worker, ExtensionMessageKind kind) =>
        new(kind, worker.Registration.Id, worker.Registration.ProtocolMajor, worker.Registration.ProtocolMinor, worker.Generation);

    private static bool Matches(Worker worker, ExtensionMessage actual, ExtensionMessageKind kind) =>
        actual.Kind == kind && actual.Id == worker.Registration.Id && actual.Major == worker.Registration.ProtocolMajor &&
        actual.Minor == worker.Registration.ProtocolMinor && actual.Generation == worker.Generation;
}
