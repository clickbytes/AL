using global::Modules;

namespace AL.Session.Contracts;

/// <summary>Starts the agent CLI of a profile. The executable is an approved identity without arguments.</summary>
[Operation("al.session.create.agent", 1, "Start an agent with a saved profile.", TimeoutMs = 15000)]
public sealed record CreateAgentSession(Guid ProfileId, CliLaunchRequest Executable, AgentStartMode Start,
    int Columns, int Rows, string? ConversationId = null, string? Domain = null, int? ScrollbackLines = null)
    : ICommand<SessionInfo>
{
    public override string ToString() => nameof(CreateAgentSession);
}

[Operation("al.session.create.agent.shell", 1, "Start a shell that uses a saved agent profile.", TimeoutMs = 15000)]
public sealed record CreateAgentShell(Guid ProfileId, string Shell, int Columns, int Rows,
    string? WorkingDirectory = null, string? Domain = null, int? ScrollbackLines = null) : ICommand<SessionInfo>
{
    public override string ToString() => nameof(CreateAgentShell);
}

[Operation("al.session.agent.sessions", 1, "List the profile of each live agent terminal.", TimeoutMs = 15000)]
public sealed record ListSessionProfiles : IQuery<SessionProfile[]>;
