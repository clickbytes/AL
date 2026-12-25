using AL.Agents;
using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>What Desktop notes about a run when it starts an agent, and what it reads back before a resume.</summary>
internal static class AgentRunRecords
{
    /// <summary>Notes the AL session of every agent this start creates. A sign-in is not a run.</summary>
    internal static Func<SessionController, (int, int), Task<SessionInfo?>> Noting(
        Func<SessionController, (int, int), Task<SessionInfo?>> create, AgentStartMode mode, Func<Guid, Task> started) =>
        async (owner, grid) =>
        {
            var session = await create(owner, grid);
            if (session is not null && mode != AgentStartMode.SignIn) await started(session.Id);
            return session;
        };

    /// <summary>A failed write costs only the assignment, so it never fails the start.</summary>
    internal static Task AssignAsync(Guid run, Guid workspace) => Task.Run(() =>
    {
        try { WorkspaceStorage.RunWorkspaces().Assign(run, workspace); }
        catch (Exception failure) when (AgentHistorySource.Expected(failure))
        {
            UiFailureReporter.Record(failure, "Agent history");
        }
    });

    /// <summary>The conversation that an ended run had open, or null when AL cannot tell which it was.</summary>
    internal static Task<string?> ReadLastConversationAsync(Guid session) => Task.Run(() =>
    {
        try
        {
            // A conversation that was named at the start and never used may not exist.
            return AgentRunStore.OpenDefault().List().FirstOrDefault(run => run.Id == session) is
                { Conversations.Count: > 0, EndedUnconfirmed: false } run ? run.Current : null;
        }
        catch (Exception failure) when (AgentHistorySource.Expected(failure))
        {
            return null;
        }
    });

    /// <summary>The conversation each recorded run has open, by its session ID.</summary>
    internal static Task<IReadOnlyDictionary<Guid, string>> ReadCurrentConversationsAsync() =>
        Task.Run<IReadOnlyDictionary<Guid, string>>(() =>
        {
            try
            {
                return AgentRunStore.OpenDefault().List().Where(run => run.Ended is null && run.Current is not null)
                    .ToDictionary(run => run.Id, run => run.Current!);
            }
            // Without the history, the conversation each session was started with still counts.
            catch (Exception failure) when (AgentHistorySource.Expected(failure))
            {
                return new Dictionary<Guid, string>();
            }
        });
}
