using AL.Agents;
using AL.Desktop;
using AL.Discovery;
using AL.Session.Contracts;
using static AgentStartStandIns;

/// <summary>The real shared steps over the real approval and profile files, and the remembered program.</summary>
internal static class AgentStartWindowChecks
{
    internal static async Task CheckRememberedAsync(string root)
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

    // The real shared steps over the real profile and approval files of a test instance.
    internal static async Task CheckWindowAsync(string root)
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

            await CheckStartAsync(profile.Id, work, Find);
            // The approvals of this instance were removed where they were made.
            Directory.Delete(Path.Combine(Path.GetTempPath(), "AL-agent-tests", instance), recursive: true);
        }
        finally { Environment.SetEnvironmentVariable("AL_SESSION_INSTANCE", previous); }
    }

    private static async Task CheckStartAsync(Guid account, string work, Func<IAgentAdapter, CliCandidate?> find)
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
            return Task.FromResult(Cancels ? null : folder);
        }

        public Task<string?> PickFolderAsync(string title, string? proposed = null)
        {
            Log.Add("folder");
            Proposed = proposed;
            return Task.FromResult<string?>(folder);
        }
    }
}
