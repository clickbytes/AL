using System.Reflection;
using AL.Agents;
using AL.Commands;
using AL.Desktop;
using AL.Session.Contracts;
using static AgentStartStandIns;

/// <summary>How the accounts show: as labels of terminals, as commands and with the session list of the host.</summary>
internal static class AgentAccountListChecks
{
    internal static async Task CheckLabelsAsync(string root)
    {
        Directory.CreateDirectory(Path.Combine(root, "account"));
        var file = Path.Combine(root, "profiles.json");
        var store = new AgentProfileStore(file);
        var profile = store.Attach("Work", "claude", Path.Combine(root, "account"));
        var sessions = new AgentSessionProfiles();
        var accounts = new AgentAccounts(sessions, () => new AgentProfileStore(file));
        accounts.Connect();
        var changes = 0;
        accounts.Changed += () => changes++;
        var session = Guid.NewGuid();

        Expect(await accounts.ReloadAsync() && changes == 1 && accounts.LabelFor(session) is null, "No account.");
        sessions.Replace([new(session, profile.Id)]);
        Expect(changes == 2 && accounts.LabelFor(session) == "Claude Code · Work", "A session with an account.");
        Expect(await accounts.ReloadAsync() && changes == 2, "An unchanged list raises nothing.");
        var renamed = store.Rename(profile, "Home_2");
        Expect(await accounts.ReloadAsync() && changes == 3 && accounts.LabelFor(session) == "Claude Code · Home_2" &&
            accounts.CommandProfiles().Single() is { ProfileName: "Home_2", AdapterName: "Claude Code" }, "Rename.");
        store.Remove(renamed);
        Expect(await accounts.ReloadAsync() && accounts.LabelFor(session) == "Unknown account" &&
            accounts.CommandProfiles().Count == 0, "A deleted profile.");
        store.Attach("Again", "codex", Path.Combine(root, "account"));
        await accounts.ReloadAsync();
        File.WriteAllText(file, "not json");
        Expect(!await accounts.ReloadAsync() && accounts.Profiles.Single().Name == "Again",
            "An unreadable file keeps the previous list.");

        Expect(AgentPaneTitle.Compose("claude", "Claude Code · Work") == "Claude Code · Work" &&
            AgentPaneTitle.Compose("pwsh", "Codex · Work") == "PowerShell 7 · Codex · Work" &&
            AgentPaneTitle.Compose("claude", null) == "Claude Code" && AgentPaneTitle.Compose("cmd", null) == "Command Prompt" &&
            AgentPaneTitle.Named("Build", "Codex · Work") == "Build · Codex · Work", "Terminal labels.");
    }

    internal static void CheckCommands()
    {
        var catalog = new CommandCatalog(CapabilityRegistry.ForDesktop(TerminalTheme.All.Select(t => t.Name).ToArray()));
        var commands = new ContributedCommands(catalog, _ => Task.FromResult(true));
        var profile = new AgentCommandProfile(Guid.NewGuid(), "codex", "Codex", "Work");
        static Task<CommandOutcome> Said(string text) => Task.FromResult(new CommandOutcome(text));
        AgentCommandSource.Publish(commands, [profile], () => true, _ => Said("agent"), _ => Said("shell"),
            (_, axis) => Said("split " + axis));
        var shell = commands.Find(AgentCommandSource.ShellId(profile));
        Expect(shell?.Title == "New shell with Codex: Work" && commands.Find(AgentCommands.Id(profile)) is not null &&
            commands.RunAsync(shell, null, () => null).Result.Message == "shell", "Shell command.");
        var down = commands.Find(AgentCommandSource.SplitId(profile, WorkspaceAxis.Vertical));
        Expect(down?.Title == "Split down with Codex: Work" &&
            commands.Find(AgentCommandSource.SplitId(profile, WorkspaceAxis.Horizontal))?.Title == "Split right with Codex: Work" &&
            commands.RunAsync(down, Guid.NewGuid(), () => null).Result.Message == "split Vertical" &&
            commands.RunAsync(down, null, () => null).Result.Severity == NoticeSeverity.Warning, "Split commands need a terminal.");
        AgentCommandSource.Publish(commands, [], () => true, _ => Said(""), _ => Said(""), (_, _) => Said(""));
        Expect(catalog.Contributions.Count == 0, "Removed accounts leave no command.");
    }

    // The accounts are read with the session list, and a failure there leaves the list alone.
    internal static async Task CheckSessionAccountsAsync()
    {
        // Only a hang reaches the limit: the programs run side by side, and 20 seconds have passed without one.
        using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        var ct = limit.Token;
        var session = new SessionInfo(Guid.NewGuid(), "claude", 123, 456, 1, false, false);
        var account = new SessionProfile(session.Id, Guid.NewGuid());
        using var peer = new SessionReconnectChecks.Peer(Guid.NewGuid());
        await using var controller = new SessionController(
            new SessionConnection(token => peer.OpenAsync(null, token)));
        var reports = new List<IReadOnlyList<SessionProfile>>();
        controller.ProfilesReported = reports.Add;
        var connecting = controller.StartAsync();
        await peer.InventoryAsync(session, ct);
        await connecting.WaitAsync(ct);
        var refresh = typeof(SessionController).GetMethod("RefreshListAsync",
            BindingFlags.Instance | BindingFlags.NonPublic)!;
        Task Refresh() => (Task)refresh.Invoke(controller, null)!;
        async Task Answer(string op, SessionInfo[]? sessions = null, SessionProfile[]? profiles = null,
            string? error = null)
        {
            try
            {
                var request = await peer.ReceiveAsync(op, ct);
                await peer.ReplyAsync(request, ct, sessions: sessions, profiles: profiles, error: error);
            }
            catch (OperationCanceledException e) { throw new TimeoutException($"No exchange of {op} with the host.", e); }
        }

        var reading = Refresh();
        await Answer("list", [session]);
        await Answer("agent.sessions", profiles: [account]);
        await reading.WaitAsync(ct);
        Expect(reports.Single().Single() == account, "Accounts come with the session list.");

        var message = controller.Message;
        reading = Refresh();
        await Answer("list", [session]);
        await Answer("agent.sessions", error: "agent_profiles_unreadable");
        await reading.WaitAsync(ct);
        Expect(controller.Connected && controller.Sessions.Single() == session && controller.Message == message &&
            reports.Count == 1, "A failed account read must not disturb the session list.");
    }
}
