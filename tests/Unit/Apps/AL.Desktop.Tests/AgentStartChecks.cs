using System.Reflection;
using AL.Agents;
using AL.Commands;
using AL.Desktop;
using AL.Discovery;
using AL.Session.Contracts;

internal static class AgentStartChecks
{
    internal static async Task RunAsync()
    {
        var root = Directory.CreateTempSubdirectory("al-agent-start-");
        try
        {
            var files = new Files(root.FullName);
            await CheckApprovalStatesAsync(files);
            await CheckExecutableAsync(files);
            await CheckRefusalsAsync(files);
            await CheckProjectSettingsAsync(files);
            await CheckSharedLoginAsync(files);
            await CheckRepeatedAndStaleAsync(files);
            await CheckShellAsync(files);
            await CheckRememberedAsync(Path.Combine(root.FullName, "remembered"));
            await CheckLabelsAsync(Path.Combine(root.FullName, "labels"));
            CheckCommands();
            await CheckSessionAccountsAsync();
            await CheckWindowsAsync(Path.Combine(root.FullName, "windows"));
            root.Delete(recursive: true);
        }
        catch
        {
            Console.WriteLine("Agent start test folder kept: " + root.FullName);
            throw;
        }
        Console.WriteLine("PASS agent start decisions, shared login, labels, commands, session accounts and both windows");
    }

    private static async Task CheckApprovalStatesAsync(Files files)
    {
        var steps = files.Steps("claude");
        steps.Change = CliApprovalChange.Unchanged;
        Expect(await Start(steps) is not null && !steps.Log.Contains("review") && steps.Starts == 1 &&
            steps.Message == $"Started Claude Code · Work in {files.Folder}", "An unchanged approval: " + steps.Message);
        foreach (var change in new[] { CliApprovalChange.New, CliApprovalChange.Changed })
        {
            steps = files.Steps("claude");
            steps.Change = change;
            Expect(await Start(steps) is not null && steps.Log.IndexOf("review") < steps.Log.IndexOf("approve") &&
                steps.Starts == 1, "A new or changed file needs a review first.");
            steps = files.Steps("claude");
            (steps.Change, steps.Reviewed) = (change, null);
            Expect(await Start(steps) is null && !steps.Log.Contains("approve") && steps.Starts == 0 &&
                steps.Message == "Agent launch cancelled.", "A cancelled review must start nothing.");
        }
        steps = files.Steps("claude");
        steps.Approved = false;
        Expect(await Start(steps) is null && steps.Starts == 0, "Nothing starts without an approval.");
    }

    private static async Task CheckExecutableAsync(Files files)
    {
        var steps = files.Steps("claude");
        steps.OnPath = false;
        Expect(await Start(steps) is null && steps.Log.Contains("choose") && steps.Starts == 0 &&
            steps.Message.Contains("was not found"), "No executable and no choice.");
        steps = files.Steps("claude");
        (steps.OnPath, steps.Chosen) = (false, files.Executable("codex"));
        Expect(await Start(steps) is null && !steps.Log.Contains("prepare") && steps.Message.Contains("claude.exe"),
            "A file of another tool must be refused.");
        steps = files.Steps("claude");
        (steps.OnPath, steps.Chosen) = (false, files.Executable("claude"));
        Expect(await Start(steps) is not null && steps.Prepared?.ProviderId == "claude", "A chosen file of the agent.");

        var path = Path.GetDirectoryName(files.Executable("claude").FullPath)!;
        Expect(AgentExecutables.Find(Adapter("claude"), [path], [".EXE"]) is { Source: CliSource.Path, ProviderId: "claude" } &&
            AgentExecutables.Find(Adapter("codex"), [path], [".EXE"])?.ProviderId == "codex" &&
            AgentExecutables.Find(Adapter("claude"), [files.Folder], [".EXE"]) is null, "PATH lookup.");

        steps = files.Steps("claude");
        (steps.Known, steps.Picked) = (null, null);
        Expect(await Start(steps) is null && steps.Log.Contains("folder") && !steps.Log.Contains("prepare") &&
            steps.Message.Contains("No working folder"), "Without a folder the user is asked.");
        steps = files.Steps("claude");
        steps.Known = null;
        Expect(await Start(steps) is not null && steps.StartedIn == files.Folder, "A picked folder.");
        steps = files.Steps("claude");
        steps.ChosenBefore = false;
        steps.Known = Directory.CreateDirectory(Path.Combine(files.Folder, "forged")).FullName;
        Expect(await Start(steps) is not null && steps.Suggested == steps.Known && steps.StartedIn == files.Folder,
            "A folder that the user never chose is only suggested.");
        steps = files.Steps("claude");
        var recorded = Directory.CreateDirectory(Path.Combine(files.Folder, "recorded")).FullName;
        (steps.ChosenBefore, steps.LastRun) = (false, recorded);
        Expect(await Start(steps) is not null && !steps.Log.Contains("folder") && steps.StartedIn == recorded,
            "Without a chosen current folder the last run of the account gives the folder.");
        steps = files.Steps("claude");
        steps.LastRun = recorded;
        Expect(await Start(steps) is not null && !steps.Log.Contains("last") && steps.StartedIn == files.Folder,
            "A chosen current folder comes before the last run.");
        steps = files.Steps("claude");
        (steps.ChosenBefore, steps.LastRun) = (false, recorded);
        Expect(await Start(steps, new(steps.Profile!.Id, AgentStartMode.Resume, "id")) is not null &&
            !steps.Log.Contains("last") && steps.Log.Contains("folder"), "A named conversation takes no other folder.");
        steps = files.Steps("claude");
        Expect(await Start(steps) is not null && !steps.Log.Contains("folder"), "A folder chosen before needs no dialog.");
        steps = files.Steps("claude");
        var requested = Directory.CreateDirectory(Path.Combine(files.Folder, "requested")).FullName;
        Expect(await Start(steps, new(steps.Profile!.Id, AgentStartMode.Resume, "id", requested)) is not null &&
            !steps.Log.Contains("known") && steps.StartedIn == requested, "The requested folder wins.");
        steps = files.Steps("claude");
        Expect(await Start(steps, new(steps.Profile!.Id, AgentStartMode.Resume, "id", AskFolder: true)) is not null &&
            !steps.Log.Contains("known") && steps.Log.Contains("folder"),
            "A launch that asks does not take the current terminal's folder.");
        steps = files.Steps("claude");
        (steps.Known, steps.Picked) = (null, null);
        Expect(await Start(steps, new(steps.Profile!.Id, AgentStartMode.SignIn)) is not null &&
            !steps.Log.Contains("known") && !steps.Log.Contains("folder") &&
            steps.StartedIn == ((ConfigDirectoryAccount)steps.Profile!.Account).Directory, "Signing in asks for no folder.");
    }

    private static async Task CheckRefusalsAsync(Files files)
    {
        async Task Refused(Action<Steps> arrange, string message, AgentLaunch? launch = null)
        {
            var steps = files.Steps("claude");
            var id = steps.Profile!.Id;
            arrange(steps);
            Expect(await Start(steps, launch ?? new(id)) is null && steps.Starts == 0 && steps.Message.Contains(message),
                $"Expected '{message}', got '{steps.Message}'.");
        }

        await Refused(steps => steps.Profile = null, "no longer exists");
        await Refused(steps => steps.Profile = steps.Profile! with { AdapterId = "other" }, "not supported");
        await Refused(steps => steps.Profile = steps.Profile! with
        {
            Account = new ConfigDirectoryAccount(Path.Combine(files.Folder, "missing"))
        }, "profile folder");
        await Refused(steps => steps.ProfileFailure = new InvalidDataException(), "could not be read");
        await Refused(_ => { }, "working folder is unavailable",
            new(files.Steps("claude").Profile!.Id, Folder: Path.Combine(files.Folder, "missing")));
    }

    private static async Task CheckProjectSettingsAsync(Files files)
    {
        foreach (var found in new AgentLoginSettings[] { new(["apiKeyHelper"]), new([], Unreadable: true) })
        {
            var steps = files.Steps("claude");
            steps.Project = found;
            Expect(await Start(steps) is not null && steps.Log.IndexOf("project") < steps.Log.IndexOf("override") &&
                steps.Log.IndexOf("override") < steps.Log.IndexOf("approve") && steps.Remembered == found,
                "A project that may replace the login is confirmed, and the answer is kept.");
            steps = files.Steps("claude");
            (steps.Project, steps.Accepted) = (found, true);
            Expect(await Start(steps) is not null && !steps.Log.Contains("override"),
                "Accepted findings are not asked about again.");
            steps = files.Steps("claude");
            (steps.Project, steps.Proceed) = (found, false);
            Expect(await Start(steps) is null && steps.Starts == 0 && steps.Message == "Launch cancelled." &&
                steps.Remembered is null, "A declined project warning starts nothing.");
            steps = files.Steps("claude");
            steps.Project = found;
            Expect(await Start(steps, new(steps.Profile!.Id, AgentStartMode.SignIn)) is not null &&
                !steps.Log.Contains("override"), "Signing in uses no project.");
        }
        var harmless = files.Steps("claude");
        Expect(await Start(harmless) is not null && !harmless.Log.Contains("override") && harmless.Remembered is not null,
            "A harmless project needs no question and forgets earlier findings.");

        var store = new AcceptedProjectSettings(Path.Combine(files.Folder, "accepted.json"));
        var named = new AgentLoginSettings(["b", "a"]);
        store.Remember("claude", files.Folder, named);
        Expect(store.Covers("claude", files.Folder.ToUpperInvariant() + "\\", new(["a", "b"])) &&
            !store.Covers("codex", files.Folder, named) && !store.Covers("claude", files.Folder, new(["a", "b", "c"])) &&
            !store.Covers("claude", files.Folder, named with { Unreadable = true }),
            "Only the same findings of the same agent and folder are covered.");
        store.Remember("claude", files.Folder, new([]));
        Expect(!store.Covers("claude", files.Folder, named), "A clean result forgets the folder.");
    }

    private static async Task CheckSharedLoginAsync(Files files)
    {
        Steps Live(string adapter, bool sameProfile = true)
        {
            var steps = files.Steps(adapter);
            steps.Live = [new(Guid.NewGuid(), sameProfile ? steps.Profile!.Id : Guid.NewGuid())];
            return steps;
        }

        var steps = Live("codex");
        Expect(await Start(steps) is not null && steps.Log.IndexOf("live") < steps.Log.IndexOf("confirm") &&
            steps.Log.IndexOf("confirm") < steps.Log.IndexOf("approve"), "A second process needs a confirmation.");
        steps = Live("codex");
        steps.Proceed = false;
        Expect(await Start(steps) is null && steps.Starts == 0, "A declined warning starts nothing.");
        steps = Live("codex", sameProfile: false);
        Expect(await Start(steps) is not null && !steps.Log.Contains("confirm"), "Another account needs no warning.");
        steps = Live("claude");
        Expect(await Start(steps) is not null && !steps.Log.Contains("live") && !steps.Log.Contains("confirm"),
            "A shareable login needs no warning.");
        steps = Live("codex");
        steps.Live = null;
        Expect(await Start(steps) is null && steps.Starts == 0, "An unanswered host question starts nothing.");
    }

    private static async Task CheckRepeatedAndStaleAsync(Files files)
    {
        var flow = new AgentStartFlow();
        var steps = files.Steps("claude");
        var held = new TaskCompletionSource();
        steps.Hold = held.Task;
        var first = flow.StartAgentAsync(new(steps.Profile!.Id), steps);
        var second = flow.StartAgentAsync(new(steps.Profile.Id), steps);
        Expect(await second is null && flow.Busy, "A repeated click must not start another session.");
        held.SetResult();
        Expect(await first is not null && steps.Starts == 1 && !flow.Busy, "The first click starts one session.");

        // The window closes while each call or dialog is open. Nothing may follow that call.
        var complete = files.Steps("codex");
        (complete.OnPath, complete.Known, complete.Change) = (false, null, CliApprovalChange.New);
        complete.Chosen = files.Executable("codex");
        complete.Project = new(["any"]);
        complete.Live = [new(Guid.NewGuid(), complete.Profile!.Id)];
        Expect(await Start(complete) is not null, "The full path through every dialog.");
        foreach (var closeAt in complete.Log.Where(call => call != "start"))
        {
            steps = files.Steps("codex");
            (steps.OnPath, steps.Known, steps.Change) = (false, null, CliApprovalChange.New);
            steps.Chosen = files.Executable("codex");
            steps.Project = new(["any"]);
            steps.Live = [new(Guid.NewGuid(), steps.Profile!.Id)];
            steps.CloseAt = closeAt;
            Expect(await Start(steps) is null && steps.Starts == 0 && steps.Log[^1] == closeAt && steps.Message == "",
                $"A closed window continued after '{closeAt}': {string.Join(' ', steps.Log)}");
        }
    }

    private static async Task CheckShellAsync(Files files)
    {
        var steps = files.Steps("codex");
        Expect(await new AgentStartFlow().StartShellAsync(steps.Profile!.Id, steps) is not null &&
            steps.Message == $"Opened PowerShell 7 with Codex · Work in {files.Folder}" &&
            !steps.Log.Contains("approve") && !steps.Log.Contains("path"), "Shell with an account: " + steps.Message);
        foreach (var (adapter, asks) in new[] { ("codex", true), ("claude", false) })
        {
            steps = files.Steps(adapter);
            steps.Live = [new(Guid.NewGuid(), steps.Profile!.Id)];
            steps.Proceed = false;
            Expect(await new AgentStartFlow().StartShellAsync(steps.Profile.Id, steps) is null == asks &&
                steps.Log.Contains("confirm") == asks && steps.Starts == (asks ? 0 : 1), "A shell on a login in use: " + adapter);
        }
    }

    private static async Task CheckRememberedAsync(string root)
    {
        Directory.CreateDirectory(root);
        var tool = Path.Combine(root, "claude.exe");
        File.Copy(Environment.ProcessPath!, tool);
        var store = new RememberedApprovals(new CliApprovalStore(Path.Combine(root, "approvals.json")));
        async Task<CliApproval?> Find() => (await AgentApprovals.FindRememberedAsync(Adapter("claude"), [root], [".EXE"],
            () => store, default)).Approval;

        Expect(await Find() is null, "A new file has no remembered approval.");
        var snapshot = CliDiscovery.PrepareApproval(AgentExecutables.Find(Adapter("claude"), [root], [".EXE"])!,
            [root], [".EXE"])!;
        await store.ReviewAsync(snapshot, _ => Task.FromResult<CliLaunchInput?>(new(root, [])),
            message => throw new InvalidOperationException(message));
        Expect(await Find() is { } approval && approval.Candidate.FullPath == tool, "A confirmed file.");
        File.SetLastWriteTimeUtc(tool, DateTime.UtcNow.AddDays(-1));
        Expect(await Find() is null, "A changed file needs a new review.");
        File.Delete(tool);
        Expect(await Find() is null, "A missing file.");
    }

    private static async Task CheckLabelsAsync(string root)
    {
        Directory.CreateDirectory(Path.Combine(root, "account"));
        var file = Path.Combine(root, "profiles.json");
        var store = new AgentProfileStore(file);
        var profile = store.Attach("Work", "claude", Path.Combine(root, "account"));
        var sessions = new AgentSessionProfiles();
        var accounts = new AgentAccounts(sessions, () => new AgentProfileStore(file));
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

    private static void CheckCommands()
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
    private static async Task CheckSessionAccountsAsync()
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

    // The real shared steps over the real profile and approval files of a test instance.
    private static async Task CheckWindowsAsync(string root)
    {
        var previous = Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE");
        var instance = Guid.NewGuid().ToString("N");
        Environment.SetEnvironmentVariable("AL_SESSION_INSTANCE", instance);
        try
        {
            var work = Directory.CreateDirectory(Path.Combine(root, "work")).FullName;
            var tool = Path.Combine(root, "claude.exe");
            File.Copy(Environment.ProcessPath!, tool);
            var store = AgentProfileStore.OpenDefault();
            var profile = store.Attach("Work", "claude", Directory.CreateDirectory(Path.Combine(root, "account")).FullName);
            CliCandidate? Find(IAgentAdapter adapter) => AgentExecutables.ForAdapter(adapter, tool);

            await CheckMainKindAsync(profile.Id, work, Find);
            await CheckPaneKindAsync(profile.Id, work, Find);
            // The approvals of this instance were removed where they were made.
            Directory.Delete(Path.Combine(Path.GetTempPath(), "AL-agent-tests", instance), recursive: true);
        }
        finally { Environment.SetEnvironmentVariable("AL_SESSION_INSTANCE", previous); }
    }

    private static async Task CheckMainKindAsync(Guid account, string work, Func<IAgentAdapter, CliCandidate?> find)
    {
        Task<SessionInfo?> Run(Window window, Dialogs dialogs, Func<IAgentAdapter, CliCandidate?> lookup) =>
            new AgentStartFlow().StartAgentAsync(new(account), new AgentStartSteps(window, dialogs, null, lookup));

        var (window, dialogs) = (new Window(), new Dialogs(work));
        dialogs.Cancels = true;
        Expect(await Run(window, dialogs, find) is null && window.Launched is null &&
            window.Message == "Agent launch cancelled.", "A cancelled shared review: " + window.Message);
        dialogs = new(work);
        Expect(await Run(window, dialogs, find) is not null && window.Launched == account &&
            dialogs.Log.SequenceEqual(["folder", "review"]), "A shared start: " + window.Message);

        // Any program can print a prompt, so the folder read from it is only offered in the picker.
        var printed = Directory.CreateDirectory(Path.Combine(work, "printed")).FullName;
        (window, dialogs) = (new Window { Known = printed }, new Dialogs(work) { Cancels = true });
        await Run(window, dialogs, find);
        Expect(dialogs.Log.SequenceEqual(["folder", "review"]) && dialogs.Proposed == printed,
            "A folder read from the terminal was used without the user's choice: " + string.Join(' ', dialogs.Log));

        (window, dialogs) = (new Window { Known = printed, Chosen = printed }, new Dialogs(work) { Cancels = true });
        await Run(window, dialogs, find);
        Expect(dialogs.Log.SequenceEqual(["review"]), "A folder chosen before was asked for again.");
        await CheckChosenFoldersAsync(printed);

        window = new();
        dialogs = new(work) { Confirms = false };
        Expect(await Run(window, dialogs, _ => null) is null && dialogs.Log.SequenceEqual(["Locate Claude Code?"]) &&
            window.Message.Contains("was not found"), "A declined search for the executable.");
        dialogs = new(work);
        Expect(await Run(window, dialogs, _ => null) is null && dialogs.Log.SequenceEqual(["Locate Claude Code?", "pick"]),
            "A confirmed search opens the picker.");

        var settings = Path.Combine(Directory.CreateDirectory(Path.Combine(work, ".claude")).FullName, "settings.local.json");
        File.WriteAllText(settings, """{"env":{"ANTHROPIC_API_KEY":"never-shown"}}""");
        (window, dialogs) = (new(), new(work) { Confirms = false });
        Expect(await Run(window, dialogs, find) is null && window.Launched is null &&
            dialogs.Log.SequenceEqual(["folder", "review", "Check project settings"]) &&
            dialogs.Message.Contains("login: ANTHROPIC_API_KEY.") && !dialogs.Message.Contains("never-shown"),
            "Project settings are named before the start: " + dialogs.Message);
        Directory.Delete(Path.GetDirectoryName(settings)!, recursive: true);

        // Without PATH and without a replaced lookup, the approved file is found again.
        var path = Environment.GetEnvironmentVariable("PATH");
        try
        {
            Environment.SetEnvironmentVariable("PATH", "");
            await RememberedApprovals.Open().ReviewAsync(
                CliDiscovery.PrepareApproval(find(Adapter("claude"))!, [], [])!,
                _ => Task.FromResult<CliLaunchInput?>(new(work, [])), message => throw new InvalidOperationException(message));
            (window, dialogs) = (new(), new(work));
            Expect(await new AgentStartFlow().StartAgentAsync(new(account), new AgentStartSteps(window, dialogs, null)) is not null &&
                dialogs.Log.SequenceEqual(["folder"]), "A chosen executable starts again without a question: " + window.Message);
            await CheckUnusableRememberedAsync(account, work, find(Adapter("claude"))!.FullPath);
        }
        finally
        {
            Environment.SetEnvironmentVariable("PATH", path);
            Directory.Delete(DesktopDataFolder.Resolve("Approvals", "AL-approval-tests", "", out _), recursive: true);
        }
    }

    // Nothing but a project folder or a recorded run makes a folder a chosen one.
    private static async Task CheckChosenFoldersAsync(string folder)
    {
        var run = Guid.NewGuid();
        var workspace = Guid.NewGuid();
        Expect(!await ChosenAgentFolders.ContainsAsync(workspace, folder), "An unused folder counted as chosen.");
        var store = AgentRunStore.OpenDefault();
        store.Save(new AgentRun(run, "claude", Guid.NewGuid(), folder, 1, 1, DateTimeOffset.UtcNow, []));
        try
        {
            Expect(await ChosenAgentFolders.ContainsAsync(workspace, folder.ToUpperInvariant() + "\\") &&
                !await ChosenAgentFolders.ContainsAsync(workspace, Path.Combine(folder, "below")),
                "The folder of a recorded run, and only that one, counts as chosen.");
        }
        finally { store.Delete([run]); }
    }

    // The remembered file is replaced by something that cannot run. PATH is empty here.
    private static async Task CheckUnusableRememberedAsync(Guid account, string work, string remembered)
    {
        var other = Path.Combine(Directory.CreateDirectory(Path.Combine(work, "new tool")).FullName, "claude.exe");
        File.Copy(remembered, other);
        File.WriteAllText(remembered, "This is no longer a program.");
        var store = RememberedApprovals.Open();
        async Task<(Window Window, Dialogs Dialogs, SessionInfo? Started)> Run(Action<Dialogs> arrange)
        {
            var (window, dialogs) = (new Window(), new Dialogs(work) { Picks = AgentExecutables.Chosen(other) });
            arrange(dialogs);
            var started = await new AgentStartFlow().StartAgentAsync(new(account),
                new AgentStartSteps(window, dialogs, null));
            return (window, dialogs, started);
        }

        var (window, dialogs, started) = await Run(asked => asked.Confirms = false);
        Expect(started is null && window.Launched is null &&
            dialogs.Log.SequenceEqual(["folder", "Locate Claude Code?"]) &&
            dialogs.Message.Contains("can no longer run") && dialogs.Message.Contains(remembered) &&
            window.Message == "The remembered Claude Code file can no longer run. Nothing was started." &&
            store.ApprovedPaths("claude").SequenceEqual([remembered]),
            "The user is told and offered another file: " + window.Message + " " + dialogs.Message);
        (window, dialogs, started) = await Run(asked => asked.Cancels = true);
        Expect(started is null && dialogs.Log.SequenceEqual(["folder", "Locate Claude Code?", "pick", "review"]) &&
            store.ApprovedPaths("claude").SequenceEqual([remembered]),
            "A new file is reviewed, and a cancelled review keeps the old entry: " + window.Message);
        (window, dialogs, started) = await Run(_ => { });
        Expect(started is not null && window.Launched == account &&
            dialogs.Log.SequenceEqual(["folder", "Locate Claude Code?", "pick", "review"]) &&
            store.ApprovedPaths("claude").SequenceEqual([other]),
            "The approved file replaces the entry: " + window.Message);
        File.Copy(other, remembered, overwrite: true);
    }

    private static async Task CheckPaneKindAsync(Guid account, string work, Func<IAgentAdapter, CliCandidate?> find)
    {
        async Task<(RestoredPane Pane, Dialogs Dialogs)> Run(Action<RestoredPane, Dialogs>? arrange = null,
            Guid? saved = null, string? folder = null)
        {
            var (pane, dialogs) = (new RestoredPane(), new Dialogs(work));
            arrange?.Invoke(pane, dialogs);
            await new PaneAgentStart(pane).RunAsync(saved ?? account, AgentStartMode.PickConversation, new AgentStartFlow(),
                window => new AgentStartSteps(window, dialogs, null, find),
                id => SavedProfileLauncher.AccountRefusalAsync(id), () => Task.FromResult(folder));
            return (pane, dialogs);
        }

        var (pane, dialogs) = await Run(folder: work);
        Expect(pane.Created == account && pane.Shown == pane.Session && dialogs.Log.SequenceEqual(["review"]) &&
            pane.Message == $"Started Claude Code · Work in {work}", "A pane start in the saved folder: " + pane.Message);
        (pane, dialogs) = await Run(folder: Path.Combine(work, "gone"));
        Expect(pane.Shown is not null && dialogs.Log.SequenceEqual(["folder", "review"]), "A folder that is gone is asked for.");

        (pane, dialogs) = await Run(saved: Guid.NewGuid());
        Expect(pane.Created is null && dialogs.Log.Count == 0 && pane.Message.Contains("account"),
            "A missing account stops the start: " + pane.Message);
        (pane, _) = await Run((_, asked) => asked.Cancels = true);
        Expect(pane.Created is null && pane.Message == "Agent launch cancelled.", "A cancelled pane review.");

        (pane, _) = await Run((closing, asked) => asked.OnReview = () => closing.Closing = true);
        Expect(pane.Created is null && pane.Message == "", "A window closed during the review: " + pane.Message);
        foreach (var change in new Action<RestoredPane>[] { item => item.Generation = Guid.NewGuid(), item => item.Empty = false })
        {
            (pane, _) = await Run((changed, asked) => asked.OnReview = () => change(changed));
            Expect(pane.Created is null && pane.Shown is null && pane.Message.Contains("Nothing was started"),
                "A changed host or filled pane during the review: " + pane.Message);
            (pane, _) = await Run((changed, _) => changed.OnCreate = () => change(changed));
            Expect(pane.Created == account && pane.Shown is null && pane.Message.Contains("could not show it"),
                "A change while the agent started: " + pane.Message);
        }
        (pane, _) = await Run((hidden, _) => hidden.View = PaneAgentView.Hidden);
        Expect(pane.Created == account && pane.Message.Contains("could not show it") &&
            pane.Message.Contains("terminal list"), "A pane that cannot show says where the agent is.");
        (pane, _) = await Run((brief, _) => brief.View = PaneAgentView.Ended);
        Expect(pane.Created == account && pane.Message == "",
            "The bar of the pane speaks for an agent that ended at once: " + pane.Message);
    }

    private static Task<SessionInfo?> Start(Steps steps, AgentLaunch? launch = null) =>
        new AgentStartFlow().StartAgentAsync(launch ?? new(steps.Profile!.Id), steps);

    private static IAgentAdapter Adapter(string id) => AgentCatalog.BuiltIn.Find(id)!;

    private static void Expect(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }

    private sealed class Window : IAgentStartWindow
    {
        internal Guid? Launched;
        internal string Message = "";
        internal string? Known, Chosen;

        public bool Current => true;
        public void Say(string message, NoticeSeverity severity) => Message = message;
        public Task<IReadOnlyList<SessionProfile>?> ReadSessionProfilesAsync() =>
            Task.FromResult<IReadOnlyList<SessionProfile>?>([]);
        public Task<string?> KnownFolderAsync() => Task.FromResult(Known);
        public Task<bool> ChoseFolderBeforeAsync(string folder) => Task.FromResult(folder == Chosen);

        public Task<SessionInfo?> LaunchAsync(Guid account, Func<SessionController, (int, int), Task<SessionInfo?>> create)
        {
            Launched = account;
            return Task.FromResult<SessionInfo?>(new(Guid.NewGuid(), "claude", 1, 1, 1, true, false));
        }
    }

    private sealed class Dialogs(string folder) : IAgentStartDialogs
    {
        internal List<string> Log { get; } = [];
        internal string Message = "";
        internal bool Confirms = true;
        internal bool Cancels;
        internal Action? OnReview;
        internal CliCandidate? Picks;
        internal string? Proposed;

        public Task<bool> ConfirmAsync(string title, string message, string action)
        {
            Log.Add(title);
            Message = message;
            return Task.FromResult(Confirms);
        }

        public Task<CliCandidate?> PickExecutableAsync()
        {
            Log.Add("pick");
            return Task.FromResult(Picks);
        }

        public Task<string?> ReviewAsync(CliApprovalSnapshot snapshot, string directory)
        {
            Log.Add("review");
            OnReview?.Invoke();
            return Task.FromResult(Cancels ? null : folder);
        }

        public Task<string?> PickFolderAsync(string title, string? proposed = null)
        {
            Log.Add("folder");
            Proposed = proposed;
            return Task.FromResult<string?>(folder);
        }
    }

    private sealed class RestoredPane : IRestoredAgentPane
    {
        internal Guid Session { get; } = Guid.NewGuid();
        internal Guid? Created, Shown;
        internal PaneAgentView View = PaneAgentView.Shown;
        internal Action? OnCreate;
        internal string Message = "";

        public bool Closing { get; set; }
        public bool Connected => true;
        public Guid Generation { get; set; } = Guid.NewGuid();
        public bool Empty { get; set; } = true;
        public void Say(string message, NoticeSeverity severity) => Message = message;
        public Task<IReadOnlyList<SessionProfile>?> ReadSessionProfilesAsync() =>
            Task.FromResult<IReadOnlyList<SessionProfile>?>([]);

        public Task<SessionInfo?> CreateAsync(Guid account, Guid generation, Func<bool> current,
            Func<SessionController, Task<SessionInfo?>> create, Action<string> refused)
        {
            Created = account;
            OnCreate?.Invoke();
            return Task.FromResult<SessionInfo?>(new(Session, "claude", 1, 1, 1, true, false));
        }

        public Task<PaneAgentView> ShowAsync(Guid session, Guid generation)
        {
            if (View == PaneAgentView.Shown) Shown = session;
            return Task.FromResult(View);
        }
    }

    private sealed class Files(string root)
    {
        internal string Folder { get; } = Directory.CreateDirectory(Path.Combine(root, "work")).FullName;

        internal CliCandidate Executable(string adapter)
        {
            var path = Path.Combine(Directory.CreateDirectory(Path.Combine(root, "tools")).FullName, adapter + ".exe");
            if (!File.Exists(path)) File.WriteAllBytes(path, [0]);
            return CliDiscovery.ManualCandidate(adapter, path)!;
        }

        internal Steps Steps(string adapter) => new(Executable(adapter), Folder)
        {
            Profile = new(Guid.NewGuid(), "Work", adapter, new ConfigDirectoryAccount(Folder))
        };
    }

    private sealed class Steps(CliCandidate executable, string folder) : IAgentStartSteps
    {
        internal List<string> Log { get; } = [];
        internal AgentProfile? Profile;
        internal Exception? ProfileFailure;
        internal bool OnPath = true, Approved = true, Proceed = true, ChosenBefore = true;
        internal string? Suggested;
        internal CliCandidate? Chosen;
        internal CliCandidate? Prepared;
        internal CliApprovalChange Change = CliApprovalChange.Unchanged;
        internal string? Reviewed = folder, Known = folder, Picked = folder, StartedIn, CloseAt;
        internal IReadOnlyList<SessionProfile>? Live = [];
        internal AgentLoginSettings Project = new([]);
        internal Task Hold = Task.CompletedTask;
        internal int Starts;
        internal string? LastRun;
        internal bool Accepted;
        internal AgentLoginSettings? Remembered;
        internal string Message = "";

        public bool Current { get; private set; } = true;
        public string? DefaultShell => "pwsh";
        public void Say(string message, NoticeSeverity severity) => Message = message;

        private async Task<T> Call<T>(string name, T result)
        {
            Log.Add(name);
            await Hold;
            if (CloseAt == name) Current = false;
            return result;
        }

        private static CliApproval Approval(CliApprovalSnapshot snapshot) => new(snapshot.Candidate, snapshot.Identity);

        public Task<AgentProfile?> FindProfileAsync(Guid id) => ProfileFailure is { } failure
            ? Task.FromException<AgentProfile?>(failure) : Call("profile", Profile);
        public Task<CliCandidate?> FindExecutableAsync(IAgentAdapter adapter) => Call("path", OnPath ? executable : null);
        public Task<CliCandidate?> ChooseExecutableAsync(IAgentAdapter adapter, string? unusable) => Call("choose", Chosen);
        public Task ReplaceRememberedAsync(string unusable, CliApprovalSnapshot approved) => Call("replace", true);
        public Task<CliApprovalSnapshot?> PrepareAsync(CliCandidate candidate)
        {
            Prepared = candidate;
            return Call<CliApprovalSnapshot?>("prepare", new(candidate, new(1, DateTime.UnixEpoch, "")));
        }
        public Task<CliApprovalChange> CompareAsync(CliApprovalSnapshot snapshot) => Call("compare", Change);
        public Task<string?> ReviewAsync(CliApprovalSnapshot snapshot, string directory) => Call("review", Reviewed);
        public Task<CliApproval?> ApproveAsync(CliApprovalSnapshot snapshot) =>
            Call("approve", Approved ? Approval(snapshot) : null);
        public Task<AgentLoginSettings> ReadProjectSettingsAsync(IAgentAdapter adapter, string directory) => Call("project", Project);
        public Task<bool> ConfirmProjectSettingsAsync(IAgentAdapter adapter, AgentLoginSettings found) => Call("override", Proceed);
        public Task<bool> AcceptedProjectSettingsAsync(IAgentAdapter adapter, string directory, AgentLoginSettings found) =>
            Call("accepted", Accepted);
        public Task RememberProjectSettingsAsync(IAgentAdapter adapter, string directory, AgentLoginSettings found)
        {
            Remembered = found;
            return Call("remember", true);
        }
        public Task<string?> LastRunFolderAsync(Guid profileId) => Call("last", LastRun);
        public Task<string?> KnownFolderAsync() => Call("known", Known);
        public Task<bool> ChoseFolderBeforeAsync(string directory) => Call("chosen", ChosenBefore);
        public Task<string?> ChooseFolderAsync(IAgentAdapter adapter, string? suggested = null)
        {
            Suggested = suggested;
            return Call("folder", Picked);
        }
        public Task<IReadOnlyList<SessionProfile>?> ReadSessionProfilesAsync() => Call("live", Live);
        public Task<bool> ConfirmSharedLoginAsync(IAgentAdapter adapter) => Call("confirm", Proceed);

        public Task<SessionInfo?> StartAsync(AgentLaunch launch, CliApproval approval, string directory)
        {
            Starts++;
            StartedIn = directory;
            return Call<SessionInfo?>("start", Session(launch.ProfileId));
        }

        public Task<SessionInfo?> StartShellAsync(Guid profileId, string shell, string? directory)
        {
            Starts++;
            return Call<SessionInfo?>("shell", Session(profileId));
        }

        private static SessionInfo Session(Guid id) => new(id, "claude", 1, 1, 1, true, false);
    }
}
