using AL.Desktop;
using AL.Session.Contracts;

internal static class EndedPaneRuleChecks
{
    internal static void Run()
    {
        SessionEnd End(int? code, SessionEndReason reason = SessionEndReason.Exited, long ran = 60_000) =>
            new(Guid.NewGuid(), "cmd", reason, code, ran, null);
        EndedPane? Decide(string shell, SessionEnd? end, bool restarted = false, bool account = true) =>
            EndedPaneRule.Decide(shell, "Name", end, restarted, account);
        bool Offers(EndedPane? offer, string text, params EndedPaneAction[] actions) =>
            offer is not null && offer.Text == text && offer.Actions.SequenceEqual(actions);
        const EndedPaneAction again = EndedPaneAction.StartAgain, fresh = EndedPaneAction.NewConversation,
            reconnect = EndedPaneAction.Reconnect, close = EndedPaneAction.ClosePane;

        foreach (var shell in new[] { "pwsh", "cmd", "git-bash", "custom", "ssh", "generic" })
            Check(Decide(shell, End(0)) is null, $"A {shell} that ends with code 0 closes its pane.");
        Check(Offers(Decide("pwsh", End(3)), "Name ended with code 3", again, close), "A shell that failed.");
        Check(Offers(Decide("generic", End(3)), "Name ended with code 3", close), "A tool without a profile.");
        Check(Offers(Decide("ssh", End(1)), "Name ended with code 1", again, close), "SSH that failed.");
        Check(Offers(Decide("ssh", End(255)), EndedPaneRule.LostSsh, reconnect, close) &&
            Decide("ssh", End(255))!.Role == EndedPaneRule.LostSshRole, "A lost SSH connection.");
        Check(Offers(Decide("claude", End(0)), "Name ended", again, fresh, close), "An agent that ran.");
        Check(Offers(Decide("codex", End(2)), "Name ended with code 2", again, fresh, close), "An agent that failed.");
        Check(Offers(Decide("claude", End(0, ran: 4999)), EndedPaneRule.AgentRefused, again, fresh, close),
            "An agent that ended at once.");
        Check(Offers(Decide("claude", End(0, ran: 5000)), "Name ended", again, fresh, close), "Five seconds is not at once.");
        Check(Offers(Decide("claude", End(0, ran: 100), account: false), "Name ended", close) &&
            Offers(Decide("codex", End(2), account: false), "Name ended with code 2", close) &&
            Offers(Decide("claude", null, account: false), EndedPaneRule.Gone, close) &&
            Offers(Decide("claude", null, restarted: true, account: false), EndedPaneRule.Restarted, close),
            "An agent without an account cannot be started again.");
        Check(Offers(Decide("pwsh", End(3), account: false), "Name ended with code 3", again, close),
            "A shell needs no account.");
        Check(Decide("cmd", End(null, SessionEndReason.Closed)) is null, "AL ended it on purpose.");
        Check(Offers(Decide("cmd", null, restarted: true), EndedPaneRule.Restarted, again, close), "A restarted host.");
        Check(Offers(Decide("cmd", End(null, SessionEndReason.Shutdown)), EndedPaneRule.Restarted, again, close),
            "A host that stopped.");
        Check(Offers(Decide("cmd", null), EndedPaneRule.Gone, again, close), "An unknown end.");
        Check(Offers(Decide("cmd", End(0, SessionEndReason.DrainFailure)), EndedPaneRule.Gone, again, close),
            "A failed output reader.");
        Console.WriteLine("PASS only a shell that ends with code 0 or a terminal that AL ended closes its pane");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
