using AL.Session.Contracts;
using AL.Session.Transport;
using global::Modules;
using static AL.SessionHost.SessionRoutes;
using System.Globalization;

namespace AL.SessionHost;

internal sealed class ListSessionsHandler(IEnumerable<OwnedSession> sessions, Guid client) :
    IHandler<ListSessions, SessionInfo[]>
{
    public Task<SessionInfo[]> HandleAsync(ListSessions request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(sessions.Select(session => session.Describe(client))
            .Where(s => !s.Exited).OrderBy(s => s.StartedUtcTicks).ToArray());
    }
}

internal sealed class ListSessionProfilesHandler(IEnumerable<OwnedSession> sessions) :
    IHandler<ListSessionProfiles, SessionProfile[]>
{
    public Task<SessionProfile[]> HandleAsync(ListSessionProfiles request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(sessions.Where(session => session.ProfileId is not null && !session.Exited)
            .Select(session => new SessionProfile(session.Id, session.ProfileId!.Value)).ToArray());
    }
}

internal sealed class ListSessionProgramsHandler(IEnumerable<OwnedSession> sessions) :
    IHandler<ListSessionPrograms, SessionProgram[]>
{
    public Task<SessionProgram[]> HandleAsync(ListSessionPrograms request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        List<SessionProgram> programs = [];
        foreach (var session in sessions)
            if (!session.Exited && session.Program is { } report)
                programs.Add(new(session.Id, report));
        return Task.FromResult(programs.ToArray());
    }
}

// Only validated requests cross this boundary. Input and frames bypass the table.
internal static class SessionControlRoute
{
    internal static readonly SessionRoutes Routes = new(Declarations());

    internal static Route[] Declarations() =>
    [
        Bind<ListSessions, SessionInfo[]>("list", false, c => new ListSessionsHandler(c.Directory!.ActiveSessions, c.Request.Client),
            _ => new(), (r, v) => r with { Sessions = v }),
        Bind<CreateShell, SessionInfo>("create", false, c => c.Creation,
            r => new(r.Text!, r.Columns, r.Rows, r.ScrollbackLines), Describe),
        Bind<CreateDomainShell, SessionInfo>("create.domain", false, c => c.Creation,
            r => new(r.Text!, r.Columns, r.Rows, r.Domain!, r.ScrollbackLines), Describe),
        Bind<CreateFolderShell, SessionInfo>("create.folder", false, c => c.Creation,
            r => new(r.Text!, r.Columns, r.Rows, r.WorkingDirectory!, r.Domain, r.ScrollbackLines), Describe),
        Bind<CreateCliSession, SessionInfo>("create.cli", false, c => c.Creation,
            r => new(r.Cli!, r.Columns, r.Rows, r.Domain, r.ScrollbackLines), Describe),
        Bind<CreateSshSession, SessionInfo>("create.ssh", false, c => c.Creation,
            r => new(r.Ssh!, r.Columns, r.Rows, r.Domain, r.ScrollbackLines), Describe),
        Bind<CreateProviderSession, SessionInfo>("create.extension", false, c => c.Creation,
            r => new(r.Extension!, r.Columns, r.Rows, r.Domain, r.ScrollbackLines), Describe),
        Bind<CreateAgentSession, SessionInfo>("create.agent", false, c => c.Creation,
            r => new(r.Agent!.ProfileId, r.Cli!, r.Agent.Start, r.Columns, r.Rows, r.Agent.ConversationId, r.Domain,
                r.ScrollbackLines), Describe),
        Bind<CreateAgentShell, SessionInfo>("create.agent.shell", false, c => c.Creation,
            r => new(r.Agent!.ProfileId, r.Text!, r.Columns, r.Rows, r.WorkingDirectory, r.Domain,
                r.ScrollbackLines), Describe),
        Bind<ListSessionProfiles, SessionProfile[]>("agent.sessions", false,
            c => new ListSessionProfilesHandler(c.Directory!.ActiveSessions), _ => new(), (r, v) => r with { Profiles = v }),
        Bind<ListSessionPrograms, SessionProgram[]>("terminal.programs", false,
            c => new ListSessionProgramsHandler(c.Directory!.ActiveSessions), _ => new(), (r, v) => r with { Programs = v }),
        Bind<ReadSessionPrompts, TerminalPrompts>("terminal.prompts", true, c => c.Control,
            r => new(r.Session), (r, v) => r with { Prompts = v }),
        Bind<ReadSessionEnd, SessionEndAnswer>("terminal.end", false,
            c => new ReadSessionEndHandler(c.Directory!), r => new(r.Session), (r, v) => r with { End = v }),
        Bind<ReadSessionIdle, SessionIdle>("terminal.idle", true, c => c.Control,
            r => new(r.Session), (r, v) => r with { Idle = v }),
        Bind<AttachSession, SessionInfo>("attach", true, c => c.Control,
            r => new(r.Session), Describe),
        Bind<TakeSession, SessionInfo>("take", true, c => c.Control,
            r => new(r.Session, r.Epoch), Describe),
        Bind<ClaimSession, SessionInfo>("claim", true, c => c.Control,
            r => new(r.Session, r.Epoch), Describe),
        Bind<DetachSession, SessionAcknowledgement>("detach", true, c => c.Control,
            r => new(r.Session), Acknowledge),
        Bind<CloseSession, SessionAcknowledgement>("close", true, c => c.Control,
            r => new(r.Session, r.Epoch), Acknowledge),
        Bind<EndIdleSession, SessionAcknowledgement>("close.idle", true, c => c.Control,
            r => new(r.Session, r.Epoch), Acknowledge),
        Bind<ReadSessionResources, TerminalResourceSnapshot>("resources", true, c => c.Control,
            r => new(r.Session), Resources),
        Bind<SetSessionCpuLimit, TerminalResourceSnapshot>("resources.cpu", true, c => c.Control,
            r => new(r.Session, r.Epoch, Parse(r.Text)), Resources),
        Bind<ListAdmissionDomains, TerminalDomainsSnapshot>("domains", false, c => new SessionDirectory.DomainQuery(c.Directory!),
            _ => new(), Domains),
        Bind<SetDomainSlotLimit, TerminalDomainsSnapshot>("domains.limit", true, c => new SessionDirectory.DomainControlHandler(c.Directory!, c.Control, c.Domain!),
            r => new(r.Session, r.Epoch, r.Domain!, Parse(r.Text)), Domains)
    ];

    internal static Task<Reply> DispatchDirectory(Request request, Reply reply, SessionDirectory directory, CancellationToken ct) =>
        Routes.Dispatch(new(request, reply, directory, null, null), ct) ??
        Task.FromResult(reply with { Error = SessionErrorCodes.UnknownOp });

    internal static Task<Reply>? Dispatch(Request request, Reply reply, OwnedSession session, CancellationToken ct,
        SessionDirectory? directory = null, string? domain = null) =>
        Routes.Dispatch(new(request, reply, directory, session, domain), ct);

    private static int Parse(string? text) => int.Parse(text!, NumberStyles.None, CultureInfo.InvariantCulture);
    private static Reply Describe(Reply reply, SessionInfo info) => reply with { Info = info };
    private static Reply Acknowledge(Reply reply, SessionAcknowledgement _) => reply;
    private static Reply Resources(Reply reply, TerminalResourceSnapshot value) => reply with { Resources = value };
    private static Reply Domains(Reply reply, TerminalDomainsSnapshot value) => reply with
    {
        Domains = value.Domains, RootSlotLimit = value.RootSlotLimit, RootReservedSlots = value.RootReservedSlots
    };
}
