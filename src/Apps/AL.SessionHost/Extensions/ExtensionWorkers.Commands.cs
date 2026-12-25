using AL.Extensions;
using AL.Session.Contracts;
using AL.Session.Transport;

namespace AL.SessionHost;

internal sealed partial class ExtensionWorkers
{
    private async Task<Reply> InvokeAsync(Request command, Reply reply, CancellationToken ct)
    {
        var scope = Scope(command);
        var request = command.Extension!;
        if (!workers.TryGetValue(scope, out var worker) || !IsBound(worker, command))
            return reply with { Error = SessionErrorCodes.ExtensionStale };
        if (worker.Process.HasExited)
        {
            await RemoveWorkerAsync(scope, failed: true);
            return reply with { Error = SessionErrorCodes.ExtensionExited };
        }
        var capability = worker.Registration.Capabilities.SingleOrDefault(item => item.Id == request.CapabilityId);
        if (capability is not { Operation: { } operation, Kind: ExtensionCapabilityKind.Command or ExtensionCapabilityKind.Query } ||
            capability.Permission is { } permission && !worker.Grants.Contains(permission))
            return reply with { Error = SessionErrorCodes.ExtensionCapabilityDenied };
        using var deadline = Deadline(CallLimit, ct);
        var invocation = Guid.NewGuid();
        try
        {
            var binary = request.Payload!;
            await ExtensionProtocol.WriteAsync(worker.Process.Input, Message(worker, ExtensionMessageKind.Invoke) with
            { InvocationId = invocation, Operation = operation, BinaryLength = binary.Length }, binary, deadline.Token);
            var result = await ExtensionProtocol.ReadAsync(worker.Process.Output, deadline.Token);
            if (!Matches(worker, result.Message, ExtensionMessageKind.Result) || result.Message.InvocationId != invocation ||
                result.Message.Operation != operation)
                throw new InvalidDataException("Extension response did not match the invocation.");
            return result.Message.Error is null
                ? reply with { Extension = new ExtensionControlResult(worker.Generation, worker.Process.ProcessId, result.Binary) }
                : reply with { Error = SessionErrorCodes.ExtensionRejected };
        }
        catch (Exception failure) when (failure is IOException or InvalidDataException or OperationCanceledException or InvalidOperationException or FormatException)
        {
            var unexpectedFailure = !ct.IsCancellationRequested &&
                (failure is IOException or OperationCanceledException || worker.Process.HasExited);
            await RemoveWorkerAsync(scope, unexpectedFailure);
            return reply with { Error = SessionErrorCodes.ExtensionOutcomeUnknown };
        }
    }

    private async Task<Reply> StopAsync(Request command, Reply reply, CancellationToken ct)
    {
        var scope = Scope(command);
        if (!workers.TryGetValue(scope, out var worker) || !IsBound(worker, command))
            return reply with { Error = SessionErrorCodes.ExtensionStale };
        var clean = false;
        var failed = false;
        using var deadline = Deadline(CallLimit, ct);
        try
        {
            await ExtensionProtocol.WriteAsync(worker.Process.Input, Message(worker, ExtensionMessageKind.Drain),
                cancellation: deadline.Token);
            var drained = await ExtensionProtocol.ReadAsync(worker.Process.Output, deadline.Token);
            clean = Matches(worker, drained.Message, ExtensionMessageKind.Drained) && drained.Binary.Length == 0;
            return clean
                ? reply with { Extension = new ExtensionControlResult() }
                : reply with { Error = SessionErrorCodes.ExtensionDrainFailed };
        }
        catch (Exception failure) when (failure is IOException or InvalidDataException or OperationCanceledException or InvalidOperationException or FormatException)
        {
            failed = !ct.IsCancellationRequested && (failure is IOException || worker.Process.HasExited);
            return reply with { Error = SessionErrorCodes.ExtensionDrainFailed };
        }
        finally
        {
            try { await RemoveWorkerAsync(scope, failed); }
            finally { if (clean) restart.Clear(scope); }
        }
    }

    private static bool IsBound(Worker worker, Request request) =>
        worker.Generation == request.Extension!.Generation && worker.Client == request.Client && worker.Epoch == request.Epoch;
}
