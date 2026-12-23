using AL.Session.Contracts;
using AL.Session.Transport;
using global::Modules;

namespace AL.Session.Client;

public sealed partial class SessionClient :
    IClient<CreateAgentSession, SessionInfo>,
    IClient<CreateAgentShell, SessionInfo>,
    IClient<ListSessionProfiles, SessionProfile[]>
{
    public async Task<bool> SupportsAgentsAsync(CancellationToken ct)
    {
        try { return (await control.CallAsync(New("agent.capabilities"), ct)).AgentVersion == 1; }
        catch (InvalidOperationException failure) when (failure.Message is SessionErrorCodes.UnknownOp or SessionErrorCodes.InvalidSession)
        {
            return false;
        }
    }

    public async Task<SessionInfo> SendAsync(CreateAgentSession request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await RequireAgentsAsync(ct);
        return Info(await control.CallAsync(New("create.agent") with
        {
            Agent = new(request.ProfileId, request.Start, request.ConversationId), Cli = request.Executable,
            Columns = request.Columns, Rows = request.Rows, Domain = request.Domain
        }, ct));
    }

    public async Task<SessionInfo> SendAsync(CreateAgentShell request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        await RequireAgentsAsync(ct);
        return Info(await control.CallAsync(New("create.agent.shell") with
        {
            Agent = new(request.ProfileId), Text = request.Shell, WorkingDirectory = request.WorkingDirectory,
            Columns = request.Columns, Rows = request.Rows, Domain = request.Domain
        }, ct));
    }

    /// <summary>Empty when the host is older: none of its sessions has a profile.</summary>
    public async Task<SessionProfile[]> SendAsync(ListSessionProfiles request, CancellationToken ct) =>
        !await SupportsAgentsAsync(ct) ? []
            : (await control.CallAsync(New("agent.sessions"), ct)).Profiles
                ?? throw new InvalidDataException("missing_session_profiles");

    private async Task RequireAgentsAsync(CancellationToken ct)
    {
        if (!await SupportsAgentsAsync(ct)) throw new InvalidOperationException(SessionErrorCodes.AgentUnavailable);
    }
}
