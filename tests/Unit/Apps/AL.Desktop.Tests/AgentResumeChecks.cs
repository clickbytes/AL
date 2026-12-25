using AL.Agents;
using AL.Desktop;
using AL.Session.Contracts;
using AL.Workspaces;

internal static class AgentResumeChecks
{
    internal static void Run()
    {
        CheckAccounts();
        CheckConversations();
        CheckPaneAccounts();
        CheckEndedTerminals();
        CheckBatchSkipsAgents();
        Console.WriteLine("PASS resume accounts and refusals, duplicate conversations and accounts of unresumed panes");
    }

    private static void CheckAccounts()
    {
        var work = Profile("Work", "claude", @"C:\fixture\claude-work");
        var other = Profile("Other", "codex", @"C:\fixture\codex-other");
        AgentProfile[] profiles = [work, other];
        var missing = Guid.NewGuid();

        Check(RecoveryAccounts.Uses("claude") && RecoveryAccounts.Uses("codex") && !RecoveryAccounts.Uses("ssh") &&
            !RecoveryAccounts.Uses(""), "only agent tools have accounts");
        Check(RecoveryAccounts.For("claude", profiles).SequenceEqual([work]), "accounts of one agent only");
        Check(RecoveryAccounts.Choices("claude", null, profiles).Select(c => c.ProfileId).SequenceEqual([null, work.Id]),
            "no account is preselected");
        Check(RecoveryAccounts.Choices("claude", missing, profiles).Select(c => c.ProfileId).SequenceEqual([null, work.Id, missing]) &&
            RecoveryAccounts.Explain("claude", missing, profiles).Contains("no longer available"),
            "a removed account stays selected and is explained");
        Check(RecoveryAccounts.Explain("codex", null, [work]) == RecoveryAccounts.NoAccount("codex"), "explains no account");

        Check(RecoveryAccounts.Refusal("claude", work.Id, profiles, _ => true) is null &&
            RecoveryAccounts.Refusal(null, other.Id, profiles, _ => true) is null, "usable account");
        Check(RecoveryAccounts.Refusal("claude", missing, profiles, _ => true)!.Contains("no longer exists"), "missing profile");
        Check(RecoveryAccounts.Refusal("claude", other.Id, profiles, _ => true)!.Contains("does not belong to Claude Code"),
            "account of another agent");
        Check(RecoveryAccounts.Refusal("claude", work.Id, profiles, path => path != @"C:\fixture\claude-work")!
            .Contains("folder"), "missing account folder");
    }

    private static void CheckConversations()
    {
        var conversations = new AgentConversations();
        var generation = Guid.NewGuid();
        var conversation = Guid.NewGuid().ToString("D");
        var session = new SessionInfo(Guid.NewGuid(), "claude", 1, 1, 1, true, false);
        Check(conversations.FindOpen(conversation, generation, [session]) is null, "nothing started yet");
        conversations.Record(generation, session.Id, conversation);
        Check(conversations.FindOpen(conversation.ToUpperInvariant(), generation, [session]) == session.Id,
            "the same conversation is found in any spelling");
        Check(conversations.FindOpen(Guid.NewGuid().ToString("D"), generation, [session]) is null &&
            conversations.FindOpen(conversation, Guid.NewGuid(), [session]) is null, "other conversation or host");
        Check(conversations.FindOpen(conversation, generation, [session with { Exited = true }]) is null &&
            conversations.FindOpen(conversation, generation, [session]) is null, "an ended session is dropped");
        conversations.Record(generation, session.Id, conversation);
        Check(conversations.FindOpen(conversation, generation, []) is null &&
            conversations.FindOpen(conversation, generation, [session]) is null, "a removed session is dropped");
    }

    private static void CheckPaneAccounts()
    {
        var account = Guid.NewGuid();
        var replacement = Guid.NewGuid();
        var session = Guid.NewGuid();
        var live = new AgentSessionProfiles();
        var saved = new WorkspacePaneSnapshot(Guid.NewGuid(), "generic", Session: new(Guid.NewGuid(), session),
            AgentProfileId: account);
        Check(PaneAgentProfile.For(null, live, saved) == account, "an unresumed pane keeps its account");
        Check(PaneAgentProfile.For(session, live, saved) == account, "an unreported saved terminal keeps its account");
        Check(PaneAgentProfile.For(Guid.NewGuid(), live, saved) is null, "another terminal does not inherit it");
        live.Replace([new SessionProfile(session, replacement)]);
        Check(PaneAgentProfile.For(session, live, saved) == replacement &&
            PaneAgentProfile.For(session, live, null) == replacement, "the live report wins");

        var pane = new WorkspacePane(saved.Id, null);
        Check(WorkspaceLayout.TryRestore(pane, pane.PaneId, out var layout), "fixture layout");
        var snapshot = PaneWorkspaceSnapshotMapper.Capture(new(Guid.NewGuid(), Guid.NewGuid(), DateTimeOffset.UtcNow, null,
            WorkspaceSnapshotKind.Automatic, WorkspaceSnapshot.CurrentSchemaVersion), Guid.NewGuid(), Guid.NewGuid(),
            WorkspaceWindowMode.Normal, "Carbon", layout!, _ => new PaneSnapshotBinding(saved.ProfileId, null, null, null,
                saved.Session, AgentProfileId: PaneAgentProfile.For(null, new AgentSessionProfiles(), saved)));
        Check(snapshot.Windows.Single().Tabs.Single().Root == saved, "saving an unresumed layout keeps the account");
    }

    private static void CheckEndedTerminals()
    {
        var account = Guid.NewGuid();
        var agent = Guid.NewGuid();
        var live = new AgentSessionProfiles();
        live.Replace([new SessionProfile(agent, account)]);
        // Exit, a lost connection and a replaced host all empty the live report.
        live.Replace([]);
        Check(live.Find(agent) is null && live.LastKnown(agent) == account, "the last known profile outlives the report");
        Check(PaneAgentProfile.For(agent, live, null) == account, "a pane keeps the account of the terminal it showed");
        var unbound = new WorkspacePaneSnapshot(Guid.NewGuid(), "cmd", Session: new(Guid.NewGuid(), agent));
        Check(PaneAgentProfile.For(null, live, unbound) == account, "an emptied pane keeps it too");
        Check(PaneAgentProfile.For(Guid.NewGuid(), live, unbound) is null &&
            PaneAgentProfile.For(Guid.NewGuid(), live, unbound with { AgentProfileId = account }) is null,
            "an ordinary terminal opened later does not inherit it");
        var started = Guid.NewGuid();
        live.Remember(started, account);
        Check(live.Find(started) is null && PaneAgentProfile.For(started, live, null) == account,
            "a terminal started here is known before the host reports it");
    }

    private static void CheckBatchSkipsAgents()
    {
        var link = new WorkspaceSessionLink(Guid.NewGuid(), Guid.NewGuid());
        var agent = new WorkspacePaneSnapshot(Guid.NewGuid(), "generic", Session: link, AgentProfileId: Guid.NewGuid());
        var shell = new WorkspacePaneSnapshot(Guid.NewGuid(), "cmd",
            Session: link with { SessionId = Guid.NewGuid() }, AgentProfileId: Guid.NewGuid());
        var split = new WorkspaceSplit(Guid.NewGuid(), WorkspaceAxis.Horizontal, 50,
            new WorkspacePane(agent.Id, null), new WorkspacePane(shell.Id, null));
        Check(WorkspaceLayout.TryRestore(split, agent.Id, out var layout), "batch layout");
        var plan = new ScreenProfileRecovery().Plan(layout!, Guid.NewGuid(), new HashSet<Guid>(), ["cmd"],
            new Dictionary<Guid, WorkspacePaneSnapshot> { [agent.Id] = agent, [shell.Id] = shell }, _ => false);
        Check(plan is { Agents: 1, Unavailable: 0 } && plan.Panes.SequenceEqual([shell]) &&
            plan.SkippedPanes("Skipped").Contains("Agents are started one by one"), "agents are not started in a batch");

        var here = link.OwnerGeneration;
        var bindings = new Dictionary<Guid, WorkspacePaneSnapshot> { [agent.Id] = agent, [shell.Id] = shell };
        Check(new ScreenProfileRecovery().Plan(layout!, here, new HashSet<Guid>(), ["cmd"], bindings, _ => false)
            .Panes.SequenceEqual([shell]), "a terminal that ended on the current host is planned");
        Check(new ScreenProfileRecovery().Plan(layout!, here, new HashSet<Guid> { shell.Session!.SessionId }, ["cmd"],
            bindings, _ => false).Panes.Count == 0, "a running terminal is not planned");
    }

    private static AgentProfile Profile(string name, string adapter, string directory) =>
        new(Guid.NewGuid(), name, adapter, new ConfigDirectoryAccount(directory));

    private static void Check(bool success, string reason)
    {
        if (!success) throw new InvalidOperationException(reason);
    }
}
