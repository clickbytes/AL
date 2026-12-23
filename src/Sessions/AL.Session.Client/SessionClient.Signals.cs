using AL.Session.Contracts;
using AL.Session.Transport;
using global::Modules;

namespace AL.Session.Client;

public sealed partial class SessionClient : IClient<ListSessionPrograms, SessionProgram[]>
{
    /// <summary>Empty when the host is older: the state of its terminals is unknown.</summary>
    public async Task<SessionProgram[]> SendAsync(ListSessionPrograms request, CancellationToken ct)
    {
        Reply reply;
        try { reply = await control.CallAsync(New("terminal.programs"), ct); }
        catch (InvalidOperationException failure) when (failure.Message is SessionErrorCodes.UnknownOp or SessionErrorCodes.InvalidSession)
        {
            return [];
        }
        return reply.Programs ?? throw new InvalidDataException("missing_session_programs");
    }

    /// <summary>Like a read of any shell, with the signals. An older host answers wrong_channel or unknown_op.</summary>
    public Task<View> ReadSignalsAsync(Guid id, long after, CancellationToken ct) => ViewAsync("read.signals", id, after, ct);

    public Task<View> FollowSignalsAsync(Guid id, long after, CancellationToken ct) => ViewAsync("follow.signals", id, after, ct);

    private async Task<View> ViewAsync(string op, Guid id, long after, CancellationToken ct)
    {
        var reply = await data.CallAsync(New(op, id) with { After = after }, ct);
        return new(Info(reply), reply.Frame, reply.EndReason,
            reply.Signals ?? throw new InvalidDataException("missing_terminal_signals"));
    }
}
