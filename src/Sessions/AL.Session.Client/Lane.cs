using System.IO.Pipes;
using System.Security.Principal;
using AL.Session.Transport;

namespace AL.Session.Client;

internal sealed class Lane(NamedPipeClientStream pipe, (int Pid, long Start) owner) : IDisposable
{
    private long sequence;
    private readonly SemaphoreSlim gate = new(1, 1);
    internal (int Pid, long Start) Owner => owner;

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
        await gate.WaitAsync(ct);
        Reply reply;
        try
        {
            using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
            budget.CancelAfter(TimeSpan.FromSeconds(15));
            await Wire.SendAsync(pipe, request with { Sequence = checked(++sequence) }, budget.Token);
            reply = await Wire.ReadReplyAsync(pipe, budget.Token);
            if (reply.RequestId != request.RequestId || reply.Version != 1 ||
                reply.Generation == default || reply.Client == default ||
                (request.Op != "hello" && (reply.Client != request.Client || reply.Generation != request.Generation)))
                throw new InvalidDataException("wrong_reply");
        }
        catch
        {
            // A partial exchange has an ambiguous outcome. Never replay it on this stream.
            Dispose();
            throw;
        }
        finally { gate.Release(); }
        if (reply.Error is not null) throw new InvalidOperationException(reply.Error);
        return reply;
    }

    public void Dispose() => pipe.Dispose();
}
