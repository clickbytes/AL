using AL.Desktop;

internal static class AgentHistoryActionChecks
{
    internal static async Task RunAsync()
    {
        await using var host = new SessionController();
        var window = new StandInWindow(host);
        var life = new StandInLife();
        var approve = false;
        var changes = new List<string>();
        var runs = new AgentHistoryRuns(host, window, life, (_, _, _, kind) =>
        {
            Check(kind == ConfirmationKind.Destructive, "destructive confirmation");
            return Task.FromResult(approve);
        }, ids => changes.Add("delete " + ids.Count), ids =>
        {
            changes.Add("forget " + ids.Count);
            return Task.CompletedTask;
        });
        var id = Guid.NewGuid();
        Check(await runs.GoToAsync(id, _ => throw new InvalidOperationException()) == "This terminal is no longer running.",
            "missing terminal does not open a different one");
        Check(await runs.DeleteAsync([id]) == "" && changes.Count == 0, "cancel keeps both stores");
        approve = true;
        life.Ending = true;
        Check(await runs.DeleteAsync([id]) == "" && changes.Count == 0, "closing keeps both stores");
        life.Ending = false;
        Check(await runs.DeleteAsync([id]) == "Deleted from AL’s history." &&
            changes is ["delete 1", "forget 1"], "delete the record before forgetting it");

        var state = new AgentResumeState { Running = true };
        var resume = new AgentHistoryResume(state, life, host, new NoticeLog(TimeProvider.System),
            () => throw new IOException("unavailable"), (_, _) => throw new InvalidOperationException(),
            failure => failure is IOException);
        var row = new AgentHistoryRow(id, Guid.NewGuid(), "codex", "Codex", "test", "", default, default,
            AgentRunPresence.Ended, "", null, true, false, [], null, null);
        var conversation = new AgentHistoryConversation("test", "example");
        Check(await resume.RunAsync(row, conversation, false) == "Finish the current resume first." && state.Running,
            "the existing recovery owns the gate");
        state.Running = false;
        Check(await resume.RunAsync(row, conversation, false) ==
            "Cannot resume this conversation. Check its account and folder." && !state.Running,
            "a failed read releases the gate");
    }

    private static void Check(bool condition, string what)
    {
        if (!condition) throw new InvalidOperationException("Agent history actions: " + what);
    }
}
