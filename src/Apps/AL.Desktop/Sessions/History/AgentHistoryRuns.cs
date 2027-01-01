namespace AL.Desktop;

/// <summary>Reads the host inventory after run links and acts on the exact record the person chose.</summary>
internal sealed class AgentHistoryRuns(SessionController host, IOpenWindows windows, IWindowLife life,
    Func<string, string, string, ConfirmationKind, Task<bool>> confirm, Action<IReadOnlyList<Guid>> delete,
    Func<IReadOnlyList<Guid>, Task> forget)
{
    internal async Task<AgentHistoryData> LoadAsync()
    {
        var (linked, inventory) = await AgentHistorySource.LinksThenSessionsAsync(AgentHistorySource.LinkedRuns,
            () => host.ReadSessionHostInventoryAsync(CancellationToken.None));
        // Without an answer of the host the window shows the sessions it remembers.
        var sessions = inventory?.Sessions ?? (host.Connected ? host.Sessions : []);
        var live = sessions.Where(session => !session.Exited).Select(session => session.Id).ToHashSet();
        return await Task.Run(() => AgentHistorySource.Load(live, linked));
    }

    internal async Task<string> GoToAsync(Guid session, Func<Guid?, Task> select)
    {
        if (await windows.TryGoToSessionAsync(session)) return "";
        if (!host.Connected || !host.Sessions.Any(item => item.Id == session && !item.Exited))
            return "This terminal is no longer running.";
        await select(session);
        return "";
    }

    internal async Task<string> DeleteAsync(IReadOnlyList<Guid> runs)
    {
        var what = runs.Count == 1 ? "the record of the ended run in this list" :
            $"the records of the {runs.Count} ended runs in this list";
        if (!await confirm("Delete agent history",
            $"Delete {what}? This deletes only AL’s record, not the conversation in the CLI.",
            "Delete record", ConfirmationKind.Destructive) || life.Ending) return "";
        await Task.Run(() => delete(runs));
        await forget(runs);
        return "Deleted from AL’s history.";
    }
}
