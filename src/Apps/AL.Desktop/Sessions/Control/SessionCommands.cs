using AL.Session.Client;
using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>
/// Runs the exchanges of one controller with its host one at a time. A failed one becomes a message here, or the
/// handling of a lost connection.
/// </summary>
internal sealed class SessionCommands(CancellationToken lifetime, Action changed, SessionReport report,
    Func<Exception, Task> lost)
{
    private readonly SemaphoreSlim operations = new(1, 1);

    /// <summary>For the reads of resources, which wait for their turn and fail in their own way.</summary>
    internal SemaphoreSlim Gate => operations;
    /// <summary>Whether no exchange is under way.</summary>
    internal bool Idle => operations.CurrentCount != 0;
    internal bool Busy { get; private set; }
    internal SessionController.InputOperation PendingInputOperation { get; private set; }

    /// <summary>Something that the user asked for. Another one is dropped while it runs.</summary>
    internal async Task CommandAsync(Func<CancellationToken, Task> action,
        SessionController.InputOperation operation = SessionController.InputOperation.None)
    {
        if (Busy || lifetime.IsCancellationRequested)
            return;
        PendingInputOperation = operation;
        Busy = true;
        changed();
        try
        {
            await RunAsync(action);
        }
        finally
        {
            PendingInputOperation = SessionController.InputOperation.None;
            Busy = false;
            changed();
        }
    }

    /// <summary>Waits for its turn and reports what failed.</summary>
    internal async Task RunAsync(Func<CancellationToken, Task> action)
    {
        if (lifetime.IsCancellationRequested) return;
        try
        {
            await operations.WaitAsync(lifetime);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        try
        {
            await action(lifetime);
        }
        catch (Exception failure)
        {
            switch (SessionCallFailure.Classify(failure, lifetime))
            {
                case SessionCallFailureKind.Cancelled:
                    break;
                case SessionCallFailureKind.ConnectionLost:
                    await lost(failure);
                    break;
                case SessionCallFailureKind.Protocol:
                    var code = ((SessionProtocolException)failure).Code;
                    report(SessionFailure.DescribeProtocol(code), NoticeSeverity.Failure,
                        code == SessionErrorCodes.SessionLimit);
                    break;
                default:
                    if (failure is InvalidOperationException known)
                        report(SessionFailure.Describe(known.Message), NoticeSeverity.Failure,
                            known.Message == SessionErrorCodes.SessionLimit);
                    else
                        UiFailureReporter.Report(failure, "Session operation");
                    break;
            }
        }
        finally
        {
            operations.Release();
        }
    }

    /// <summary>
    /// Waits for its turn for a caller that handles the failure itself. A lost connection is handled here as well.
    /// </summary>
    internal async Task<T> ExchangeAsync<T>(Func<CancellationToken, Task<T>> action, Func<bool> laneClosed,
        CancellationToken ct)
    {
        using var request = CancellationTokenSource.CreateLinkedTokenSource(lifetime, ct);
        await operations.WaitAsync(request.Token);
        try
        {
            return await action(request.Token);
        }
        catch (Exception failure) when (SessionCallFailure.Classify(failure, lifetime, ct, laneClosed()) ==
            SessionCallFailureKind.ConnectionLost)
        {
            await lost(failure);
            throw;
        }
        finally { operations.Release(); }
    }

    /// <summary>Waits for what is under way, runs the last step and takes nothing more.</summary>
    internal async Task CloseAsync(Func<Task> last)
    {
        await operations.WaitAsync();
        try { await last(); }
        finally
        {
            operations.Release();
            operations.Dispose();
        }
    }
}
