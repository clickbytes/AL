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
        "extensions.start" => StartAsync(request, reply, ct),
        "extensions.call" => InvokeAsync(request, reply, ct),
        "extensions.stop" => StopAsync(request, reply, ct),
        _ => Task.FromResult(reply with { Error = SessionErrorCodes.UnknownOp })
    };

    internal Task DisconnectAsync(Guid client) => RetireUnconfirmedAsync(new(client, PerSession: false));

    internal Task RetireSessionAsync(Guid session) => RetireUnconfirmedAsync(new(session, PerSession: true));

    // For the end of a client or a session, which goes on even if the exit of its worker stays unconfirmed.
    private async Task RetireUnconfirmedAsync(ExtensionWorkerScope scope)
    {
        try { await RetireAsync(scope); }
        catch (Exception failure) when (failure is IOException or TimeoutException or System.ComponentModel.Win32Exception)
        {
            // The process owner closes its kill-on-close job before waiting for exit.
            // A failed exit check must not stop reaping unrelated terminals.
            Console.Error.WriteLine("extension_retirement_unconfirmed");
            HostFailures.Report("extensions.retire", failure);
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
            if (!existing.Process.HasExited) return reply with { Error = SessionErrorCodes.ExtensionActive };
            await RemoveWorkerAsync(scope, failed: true);
        }
        if (restart.IsBlocked(scope)) return reply with { Error = SessionErrorCodes.ExtensionRestartBackoff };
        if (!capacity.Wait(0)) return reply with { Error = SessionErrorCodes.ExtensionCapacity };
        ExtensionWorkerProcess? process = null;
        bool published = false;
        try
        {
            using var guard = ExtensionPackage.Open(request.PackageRoot!);
            var package = guard.Package;
            var registration = package.Registration;
            if (!ExtensionRequestValidation.PackageMatches(package, request))
                return reply with { Error = SessionErrorCodes.ExtensionChanged };
            if (registration.Placement != (scope.PerSession ? ExtensionPlacementKind.PerSession : ExtensionPlacementKind.SharedWorker))
                return reply with { Error = SessionErrorCodes.ExtensionPlacementUnavailable };
            var permissions = request.Permissions!;
            if (!ExtensionRequestValidation.PermissionsMatch(permissions, registration.RequestedPermissions, out var grants))
                return reply with { Error = SessionErrorCodes.ExtensionPermissionDenied };
            ct.ThrowIfCancellationRequested();
            var limits = registration.RequestedLimits;
            process = ExtensionWorkerProcess.Start(registration.ExecutablePath, package.Root,
                limits.CpuBasisPoints, limits.MemoryBytes, limits.Processes);
            var worker = new Worker(registration, process, Guid.NewGuid(), grants, command.Client, command.Epoch, ActivatedAt: 0);
            using var deadline = Deadline(StartLimit, ct);
            await ExtensionProtocol.WriteAsync(process.Input, Message(worker, ExtensionMessageKind.Hello),
                cancellation: deadline.Token);
            var hello = await ExtensionProtocol.ReadAsync(process.Output, deadline.Token);
            if (!Matches(worker, hello.Message, ExtensionMessageKind.HelloAck) || hello.Binary.Length != 0)
                return reply with { Error = SessionErrorCodes.ExtensionHandshakeFailed };
            published = workers.TryAdd(scope, worker with { ActivatedAt = clock.GetTimestamp() });
            return published
                ? reply with { Extension = new ExtensionControlResult(worker.Generation, process.ProcessId) }
                : reply with { Error = SessionErrorCodes.ExtensionActive };
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return reply with { Error = SessionErrorCodes.ExtensionHandshakeTimeout };
        }
        catch (Exception failure) when (failure is IOException or InvalidDataException or ArgumentException or InvalidOperationException or
            FormatException or UnauthorizedAccessException or System.ComponentModel.Win32Exception or NotSupportedException)
        {
            return reply with { Error = process is null ? SessionErrorCodes.ExtensionStartFailed : SessionErrorCodes.ExtensionHandshakeFailed };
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

    // Windows can hold up the start of a program for several seconds when the computer is busy. The window that asked
    // waits 15 seconds for the reply.
    private static readonly TimeSpan StartLimit = TimeSpan.FromSeconds(12);
    private static readonly TimeSpan CallLimit = TimeSpan.FromSeconds(4);

    private static CancellationTokenSource Deadline(TimeSpan limit, CancellationToken ct)
    {
        var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(limit);
        return deadline;
    }

    private static ExtensionMessage Message(Worker worker, ExtensionMessageKind kind) =>
        new(kind, worker.Registration.Id, worker.Registration.ProtocolMajor, worker.Registration.ProtocolMinor, worker.Generation);

    private static bool Matches(Worker worker, ExtensionMessage actual, ExtensionMessageKind kind) =>
        actual.Kind == kind && actual.Id == worker.Registration.Id && actual.Major == worker.Registration.ProtocolMajor &&
        actual.Minor == worker.Registration.ProtocolMinor && actual.Generation == worker.Generation;
}
