using AL.Session.Contracts;
using global::Modules;

namespace AL.Session.Client;

public sealed partial class SessionClient : IClient<ListSessionPrograms, SessionProgram[]>
{
    public async Task<SessionProgram[]> SendAsync(ListSessionPrograms request, CancellationToken ct) =>
        (await control.CallAsync(New("terminal.programs"), ct)).Programs
            ?? throw new InvalidDataException("missing_session_programs");
}
