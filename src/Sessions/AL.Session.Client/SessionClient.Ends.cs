using AL.Session.Contracts;
using global::Modules;

namespace AL.Session.Client;

public sealed partial class SessionClient : IClient<ReadSessionEnd, SessionEndAnswer>
{
    public async Task<SessionEndAnswer> SendAsync(ReadSessionEnd request, CancellationToken ct) =>
        (await control.CallAsync(New("terminal.end", request.SessionId), ct)).End
            ?? throw new InvalidDataException("missing_session_end");
}
