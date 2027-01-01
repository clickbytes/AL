using System.Diagnostics;
using AL.Agents;
using AL.Desktop;
using AL.Discovery;
using AL.Session.Contracts;
using AL.Workspaces;
using Avalonia.Input;

internal static class AgentHistoryChecks
{
    private static readonly DateTimeOffset Day = new(2026, 12, 23, 12, 0, 0, TimeZoneInfo.Local.GetUtcOffset(new DateTime(2026, 12, 23, 12, 0, 0)));

    internal static async Task RunAsync()
    {
        CheckPresenceAndOrder();
        CheckResume();
        CheckProjects();
        CheckOpenConversations();
        CheckSearch();
        CheckShortcut();
        await CheckStartNotesAsync();
        CheckStorageHelpers();
        Console.WriteLine("PASS agent history rows, resumable conversations, project suggestions, search, the shortcut and what a start notes");
    }

    private static readonly AgentProfile Work = new(Guid.NewGuid(), "Work", "claude", new ConfigDirectoryAccount(@"C:\fixture\work"));

    private static AgentRun Run(int minutes, string folder = @"C:\code\al", bool ended = false, params (string Id, int Last)[] used) =>
        new(Guid.NewGuid(), "claude", Work.Id, folder, 1, 1, Day.AddMinutes(minutes),
            used.Select(item => new AgentRunConversation(item.Id, Day.AddMinutes(minutes), Day.AddMinutes(item.Last))).ToArray(),
            Ended: ended ? Day.AddMinutes(minutes + 50) : null, End: ended ? AgentRunEnd.Exited : null);

    private static AgentHistoryData Data(params AgentRun[] runs) => new(runs, [Work],
        new([], new Dictionary<Guid, Guid>()), new Dictionary<Guid, Guid>(), new Dictionary<Guid, string>(),
        new HashSet<Guid>(), new HashSet<Guid>(), new HashSet<string>(StringComparer.OrdinalIgnoreCase));

    private static AgentStatus Status(AgentDisplayState state) => new(state, null, "claude", 1);

    private static void CheckPresenceAndOrder()
    {
        var working = Run(10);
        var waiting = Run(0);
        var silent = Run(5);
        var other = Run(400);
        var unrecorded = Run(300);
        var ended = Run(100, ended: true);
        var data = Data(ended, unrecorded, other, silent, working, waiting) with
        {
            LiveSessions = new HashSet<Guid> { working.Id, waiting.Id, silent.Id },
            OtherHostRuns = new HashSet<Guid> { other.Id }
        };
        var rows = AgentHistory.Rows(data, new Dictionary<Guid, AgentStatus>
        {
            [working.Id] = Status(AgentDisplayState.Working), [waiting.Id] = Status(AgentDisplayState.Waiting),
            // A state never brings back a run that is not live.
            [unrecorded.Id] = Status(AgentDisplayState.Working)
        });
        Check(rows.Select(row => row.Id).SequenceEqual([waiting.Id, working.Id, silent.Id, other.Id, unrecorded.Id, ended.Id]),
            "live runs first, those that wait before the others, then by last activity");
        Check(rows.Select(row => row.State).SequenceEqual(["Waiting for you", "Working", "Running",
            "Running in another window's host", "Ended without a record", "Ended"]), "states say no more than is known");
        Check(AgentHistory.Rows(data, null)[0].State == "Running", "unknown states are not guessed");
        Check(rows[0].Title == "Claude Code · Work" &&
            AgentHistory.Rows(data with { Profiles = [] }, null)[0].Title == "Claude Code · Unknown account", "accounts");
    }

    private static string Clock(int hour, int minute) => $"{new DateTime(2030, 1, 2, hour, minute, 0):t}";

    private static void CheckResume()
    {
        const string first = "11111111-aaaa-4aaa-8aaa-111111111111";
        const string second = "22222222-bbbb-4bbb-8bbb-222222222222";
        var older = Run(0, ended: true, used: (first, 5));
        // After /clear the run has two conversations. The earlier run of the first one no longer offers it.
        var cleared = Run(60, ended: true, used: [(first, 65), (second, 110)]);
        var empty = Run(120, ended: true);
        var rows = AgentHistory.Rows(Data(older, cleared, empty), null).ToDictionary(row => row.Id);
        Check(rows[cleared.Id].Conversations.Select(item => item.Id).SequenceEqual([second, first]) && rows[cleared.Id].CanResume,
            "each conversation of a run, the last used first");
        var again = AgentHistory.Rows(Data(older, cleared, empty), null).ToDictionary(row => row.Id);
        Check(rows.Values.All(row => AgentHistory.Same(row, again[row.Id])) && !AgentHistory.Same(rows[cleared.Id], rows[empty.Id]) &&
            !AgentHistory.Same(rows[cleared.Id], rows[cleared.Id] with { Conversations = [] }), "equal rows are not shown again");
        Check(rows[cleared.Id].Conversations[0].Name == $"{Clock(13, 0)} to {Clock(13, 50)} · 22222222", rows[cleared.Id].Conversations[0].Name);
        Check(!rows[older.Id].CanResume && rows[older.Id].Note!.Contains("later run"), "a conversation is offered once");
        Check(!rows[empty.Id].CanResume && rows[empty.Id].Note == "No message was sent", "a run without a conversation");

        var live = AgentHistory.Rows(Data(cleared with { Ended = null, End = null }) with
            { LiveSessions = new HashSet<Guid> { cleared.Id } }, null).Single();
        Check(!live.CanResume && live.Conversations.Count == 0 && live.Note is null, "a live run is not resumed");
        var removed = AgentHistory.Rows(Data(cleared) with { Profiles = [] }, null).Single();
        Check(!removed.CanResume && removed.Note!.Contains("account"), "a removed account");
        var missing = AgentHistory.Rows(Data(cleared) with
            { MissingFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { @"c:\CODE\al" } }, null).Single();
        Check(missing.CanResume && missing.FolderMissing && missing.Note!.Contains("Choose another folder"), "a missing folder");
    }

    private static void CheckProjects()
    {
        var broad = new WorkspaceProject(Guid.NewGuid(), "Broad", null);
        var deep = new WorkspaceProject(Guid.NewGuid(), "Deep", null);
        var chosen = new WorkspaceProject(Guid.NewGuid(), "Chosen", null);
        var workspace = Guid.NewGuid();
        var inside = Run(0, @"C:\code\al\src", ended: true);
        var assigned = Run(1, @"C:\code\al\src", ended: true);
        var sibling = Run(2, @"C:\code\alpha", ended: true);
        var outside = Run(3, @"D:\else", ended: true);
        var data = Data(inside, assigned, sibling, outside) with
        {
            Projects = new([broad, deep, chosen], new Dictionary<Guid, Guid> { [workspace] = chosen.Id }),
            RunWorkspaces = new Dictionary<Guid, Guid> { [assigned.Id] = workspace, [outside.Id] = Guid.NewGuid() },
            ProjectFolders = new Dictionary<Guid, string> { [broad.Id] = @"C:\", [deep.Id] = @"c:\Code\AL\" }
        };
        var rows = AgentHistory.Rows(data, null);
        AgentHistoryProject? Of(AgentRun run) => rows.Single(row => row.Id == run.Id).Project;
        Check(Of(inside) == new AgentHistoryProject(deep.Id, "Deep", true), "the deepest folder suggests");
        Check(Of(assigned) == new AgentHistoryProject(chosen.Id, "Chosen", false), "the project of the session wins");
        Check(Of(sibling)?.Id == broad.Id && Of(outside) is null, "whole path segments only");
        Check(!AgentHistory.Contains(@"C:\a", @"C:\ab") && AgentHistory.Contains(@"C:\a", @"c:/A/b"), "segments");
        Check(AgentHistory.Filter(rows, null).Count == 4 && AgentHistory.Filter(rows, deep.Id).Single().Id == inside.Id &&
            AgentHistory.Filter(rows, Guid.Empty).Single().Id == outside.Id, "filter by project");
    }

    private static void CheckSearch()
    {
        var project = new WorkspaceProject(Guid.NewGuid(), "Delivery", null);
        var first = Run(0, @"C:\code\al\worktree-a", ended: true);
        var second = Run(1, @"D:\else\worktree-b", ended: true) with { End = AgentRunEnd.Failed };
        var third = Run(2, @"C:\other", ended: true) with { AdapterId = "codex", ProfileId = Guid.NewGuid() };
        var rows = AgentHistory.Rows(Data(first, second, third) with
        {
            Projects = new([project], new Dictionary<Guid, Guid>()),
            ProjectFolders = new Dictionary<Guid, string> { [project.Id] = @"C:\code" }
        }, null);
        Guid[] Found(string? query) => AgentHistory.Search(rows, query).Select(row => row.Id).Order().ToArray();
        void Expect(string? query, params AgentRun[] runs) =>
            Check(Found(query).SequenceEqual(runs.Select(run => run.Id).Order()), "search for " + query);

        Expect(null, first, second, third);
        Expect("   ", first, second, third);
        Expect(" WORK ", first, second);
        Expect("claude code · work", first, second);
        Expect("work · claude", first, second);
        Expect("codex", third);
        Expect("unknown account", third);
        Expect("worktree-B", second);
        Expect("deliv", first);
        Expect("failed", second);
        Expect("no such text");
        var byProject = AgentHistory.Filter(rows, project.Id);
        Check(AgentHistory.Search(byProject, "worktree").Single().Id == first.Id, "search works within a project");
        Check(rows.Single(row => row.Id == second.Id).Mark == AgentDisplayState.Failed &&
            rows.Single(row => row.Id == first.Id).Mark is null, "an ended run is marked only when it failed");

        var many = AgentHistory.Rows(Data(Enumerable.Range(0, 500).Select(index => Run(index, ended: true)).ToArray()), null);
        Check(AgentHistory.Search(many, "claude").Count == 500, "500 rows are found");
        // This measures speed, against a plain scan of the same texts, which a busy computer slows alike.
        var search = Best(() => AgentHistory.Search(many, "claude"));
        var scan = Best(() => many.Count(row => new[] { row.Title, row.ListTitle, row.Folder, row.State, row.Project?.Name }
            .Count(text => text?.Contains("claude", StringComparison.OrdinalIgnoreCase) == true) > 0));
        Check(search < scan * 10, $"500 rows are searched at once: {search} against {scan} for a plain scan");
    }

    // The best of five, each long enough to be measured: a busy computer may hold up any single one.
    private static TimeSpan Best(Action work)
    {
        var best = TimeSpan.MaxValue;
        for (var round = 0; round < 5; round++)
        {
            var start = Stopwatch.GetTimestamp();
            for (var repeat = 0; repeat < 20; repeat++) work();
            var taken = Stopwatch.GetElapsedTime(start);
            if (taken < best) best = taken;
        }
        return best;
    }

    private static void CheckShortcut()
    {
        const string history = "agents.history";
        const KeyModifiers chord = KeyModifiers.Control | KeyModifiers.Shift;
        var plain = ShortcutSelection.From(DesktopPreferences.Default);
        Check(plain[history] == new KeyChord(Key.Y, chord) && plain.IsValid &&
            WorkspaceShortcuts.FromEveryPage(plain, Key.Y, chord) is null &&
            WorkspaceShortcuts.TryPaneAction(plain, Key.Y, chord, out var action) &&
            action.Id == WorkspaceActionIds.AgentHistory, "Ctrl+Shift+Y opens the history");
        var changed = new ShortcutEdit(history, new KeyChord(Key.K, chord)).Apply(DesktopPreferences.Default);
        Check(ShortcutSelection.From(changed)[history] == new KeyChord(Key.K, chord), "the key can be changed");
        Check(plain.Found(ShortcutCatalog.Actions[ShortcutCatalog.IndexOf(history)], ["agent", "ctrl+shift+y"]),
            "Keyboard lists it");
    }

    private static void CheckOpenConversations()
    {
        var conversations = new AgentConversations();
        var generation = Guid.NewGuid();
        var started = Guid.NewGuid().ToString("D");
        var changed = Guid.NewGuid().ToString("D");
        var session = new SessionInfo(Guid.NewGuid(), "claude", 1, 1, 1, true, false);
        conversations.Record(generation, session.Id, started);
        var recorded = new Dictionary<Guid, string> { [session.Id] = changed };
        Check(conversations.FindOpen(changed, generation, [session], recorded) == session.Id,
            "a conversation changed inside the CLI is found");
        Check(conversations.FindOpen(started, generation, [session], recorded) is null,
            "the conversation it was started with no longer counts");
        Check(conversations.FindOpen(changed, generation, [session with { Exited = true }], recorded) is null, "ended");
        var unknown = new AgentConversations();
        Check(unknown.FindOpen(changed, generation, [session], recorded) == session.Id,
            "a session this Desktop did not start is found by its record");
    }

    private static async Task CheckStartNotesAsync()
    {
        var session = new SessionInfo(Guid.NewGuid(), "claude", 1, 1, 1, true, false);
        var noted = new List<Guid>();
        Task Note(Guid run) { noted.Add(run); return Task.CompletedTask; }
        foreach (var mode in new[] { AgentStartMode.New, AgentStartMode.Resume, AgentStartMode.Fork, AgentStartMode.PickConversation })
            await AgentRunRecords.Noting((_, _) => Task.FromResult<SessionInfo?>(session), mode, Note)(null!, (80, 24));
        await AgentRunRecords.Noting((_, _) => Task.FromResult<SessionInfo?>(session), AgentStartMode.SignIn, Note)(null!, (80, 24));
        await AgentRunRecords.Noting((_, _) => Task.FromResult<SessionInfo?>(null), AgentStartMode.New, Note)(null!, (80, 24));
        Check(noted.Count == 4 && noted.All(run => run == session.Id), "every agent run is noted, a sign-in and a failure are not");

        var window = new Window();
        var dialogs = new Dialogs();
        var steps = new AgentStartSteps(window, dialogs, null);
        await steps.ChooseFolderAsync(AgentCatalog.BuiltIn.Find("claude")!);
        Check(dialogs.Proposed == @"C:\code\al", "the folder question proposes the project folder");
    }

    private static void CheckStorageHelpers()
    {
        var project = Guid.NewGuid();
        var folder = Directory.CreateTempSubdirectory("al-project-folder-");
        var payload = ProjectFolders.Protect(project, folder.FullName);
        folder.Delete();
        Check(ProjectFolders.Decode(project, payload) == folder.FullName, "a saved folder is read also when it is gone");
        Reject(() => ProjectFolders.Decode(Guid.NewGuid(), payload), "a payload is bound to its project");
        Reject(() => ProjectFolders.Protect(project, folder.FullName), "a missing folder is not saved");
        Reject(() => ProjectFolders.Protect(project, @"\\server\share"), "a network folder is not saved");

        using var process = Process.GetCurrentProcess();
        var run = Run(0) with { ProcessId = process.Id, ProcessStartedUtcTicks = process.StartTime.ToUniversalTime().Ticks };
        Check(AgentRunProcess.IsRunning(run) && !AgentRunProcess.IsRunning(run with { ProcessStartedUtcTicks = 1 }),
            "a process is the same only with the same start time");
    }

    private static void Reject(Action action, string message)
    {
        try { action(); }
        catch (InvalidDataException) { return; }
        Check(false, message);
    }

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException($"Agent history: {message}");
    }

    private sealed class Window : IAgentStartWindow
    {
        public bool Current => true;
        public void Say(string message, NoticeSeverity severity) { }
        public Task<IReadOnlyList<SessionProfile>?> ReadSessionProfilesAsync() =>
            Task.FromResult<IReadOnlyList<SessionProfile>?>([]);
        public Task<string?> KnownFolderAsync() => Task.FromResult<string?>(null);
        public Task<string?> ProposedFolderAsync() => Task.FromResult<string?>(@"C:\code\al");
        public Task<SessionInfo?> LaunchAsync(Guid account, Func<SessionController, (int, int), Task<SessionInfo?>> create) =>
            Task.FromResult<SessionInfo?>(null);
    }

    private sealed class Dialogs : IAgentStartDialogs
    {
        internal string? Proposed;
        public Task<bool> ConfirmAsync(string title, string message, string action) => Task.FromResult(false);
        public Task<CliCandidate?> PickExecutableAsync() => Task.FromResult<CliCandidate?>(null);
        public Task<string?> ReviewAsync(CliApprovalSnapshot snapshot, string folder) => Task.FromResult<string?>(null);
        public Task<string?> PickFolderAsync(string title, string? proposed = null)
        {
            Proposed = proposed;
            return Task.FromResult<string?>(null);
        }
    }
}
