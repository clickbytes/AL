using System.IO.Pipes;
using System.Security.Principal;
using AL.Session.Transport;

namespace AL.Session.Client;

internal sealed class Lane(NamedPipeClientStream pipe, (int Pid, long Start) owner, TimeSpan? exchangeTimeout = null) : IDisposable
{
    private static readonly TimeSpan DefaultExchangeTimeout = TimeSpan.FromSeconds(15);
    private long sequence;
    private int closed;
    private readonly SemaphoreSlim gate = new(1, 1);
    internal (int Pid, long Start) Owner => owner;
    internal bool IsClosed => Volatile.Read(ref closed) != 0;

    internal static async Task<Lane> ConnectAsync(Installation setup, string name, CancellationToken ct)
    {
        var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, Installation.Options,
            TokenImpersonationLevel.Identification);
        try
        {
            await pipe.ConnectAsync(ct);
            using var process = setup.Authenticate(pipe);
            return new Lane(pipe, (process.Id, process.StartTime.ToUniversalTime().Ticks));
        }
        catch
        {
            pipe.Dispose();
            throw;
        }
    }

    internal async Task<Reply> CallAsync(Request request, CancellationToken ct)
    {
        ThrowIfClosed();
        await gate.WaitAsync(ct);
        Reply reply;
        try
        {
            ThrowIfClosed();
            using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
            budget.CancelAfter(exchangeTimeout ?? DefaultExchangeTimeout);
            await Wire.SendAsync(pipe, request with { Sequence = checked(++sequence) }, budget.Token);
            reply = await Wire.ReadReplyAsync(pipe, budget.Token);
            if (reply.RequestId != request.RequestId || reply.Version != 1 ||
                reply.Generation == default || reply.Client == default ||
                (request.Op != "hello" && (reply.Client != request.Client || reply.Generation != request.Generation)))
                throw new InvalidDataException("wrong_reply");
        }
        catch (Exception failure)
        {
            // A partial exchange has an ambiguous outcome. Never replay it on this stream.
            Dispose();
            if (failure is not OperationCanceledException)
                throw new SessionConnectionException("The exchange with the session host failed.", failure);
            if (ct.IsCancellationRequested) throw;
            const string late = "The session host did not reply in time.";
            throw new SessionConnectionException(late, new TimeoutException(late, failure));
        }
        finally { gate.Release(); }
        if (reply.Error is not null) throw new SessionProtocolException(reply.Error);
        return reply;
    }

    private void ThrowIfClosed()
    {
        if (IsClosed) throw new SessionLaneClosedException();
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref closed, 1) == 0) pipe.Dispose();
    }
}
