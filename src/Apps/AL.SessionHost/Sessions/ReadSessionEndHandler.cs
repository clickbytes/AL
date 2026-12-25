using AL.Session.Contracts;
using global::Modules;

namespace AL.SessionHost;

internal sealed class ReadSessionEndHandler(SessionDirectory directory) : IHandler<ReadSessionEnd, SessionEndAnswer>
{
    public async Task<SessionEndAnswer> HandleAsync(ReadSessionEnd request, CancellationToken ct) =>
        new(await directory.ReadEndAsync(request.SessionId).WaitAsync(ct));
}
