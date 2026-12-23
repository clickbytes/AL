using AL.Agents;
using AL.Session.Contracts;

namespace AL.SessionHost;

/// <summary>The process of an agent as the history sees it.</summary>
internal interface IAgentProcess
{
    Guid Id { get; }
    int ProcessId { get; }
    long StartedUtcTicks { get; }
    ProgramReport? Program { get; }
    string? Title { get; }
}

/// <summary>What is known about a run when its process starts.</summary>
/// <param name="Conversation">The conversation the process was started with, or null when it chooses one.</param>
/// <param name="Ask">Asks the CLI for the conversation of the process. Null when it does not answer.</param>
internal sealed record AgentRunStart(IAgentAdapter Adapter, Guid ProfileId, string Folder, string? Conversation,
    Func<AgentProcessClue, CancellationToken, Task<string?>> Ask)
{
    internal static AgentRunStart For(AgentBinding agent, CreateAgentSession request, Guid? created)
    {
        var cli = request.Executable;
        var conversation = request.Start switch
        {
            AgentStartMode.Resume => request.ConversationId,
            AgentStartMode.New when created is { } id && agent.Adapter.NewConversationArguments(id).Count > 0 => id.ToString("D"),
            _ => null
        };
        return new(agent.Adapter, request.ProfileId, cli.WorkingDirectory, conversation, async (clue, ct) =>
        {
            // The file can have changed since the start. Only an approved one runs, also for a question.
            using var approved = CliLaunchPolicy.OpenApprovedExecutable(cli);
            return approved is null ? null
                : await AgentConversationQuery.RunAsync(agent.Adapter, agent.Account, cli.Executable, clue, ct);
        });
    }
}
