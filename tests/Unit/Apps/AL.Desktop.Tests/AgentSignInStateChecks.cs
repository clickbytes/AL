using AL.Agents;
using AL.Desktop;
using AL.Discovery;

/// <summary>The sign-in state of the accounts page, with a stand-in for the status command.</summary>
internal static class AgentSignInStateChecks
{
    private const string Secret = "value-that-must-not-appear";

    private sealed record Run(AgentAccount Account, CancellationToken Cancellation,
        TaskCompletionSource<AgentStatusResult?> Result);

    internal static readonly CliApproval Approval = new(
        new CliCandidate("claude", "Claude Code", @"C:\al-tests-absent\claude.exe", CliSource.Manual, null, null,
            CliFileKind.NativeExecutable),
        new CliFileIdentity(1, DateTime.UnixEpoch, "00"));

    internal static async Task RunAsync(string root)
    {
        await CheckNotApprovedAsync(Directory.CreateDirectory(Path.Combine(root, "unapproved")).FullName);
        await CheckLimitAndStaleAsync(Directory.CreateDirectory(Path.Combine(root, "stale")).FullName);
        await CheckFailuresAsync(Directory.CreateDirectory(Path.Combine(root, "failures")).FullName);
        CheckWarnings();
        CheckStates();
        await CheckApprovalAsync(Directory.CreateDirectory(Path.Combine(root, "approval")).FullName);
        Console.WriteLine("PASS agent sign-in checks: two at a time, stale results, override names, row states and approval");
    }

    private static async Task CheckNotApprovedAsync(string root)
    {
        var (file, folders) = Profiles(root, "Work");
        File.WriteAllText(Path.Combine(folders[0], "settings.json"),
            """{"apiKeyHelper":"SECRET","env":{"ANTHROPIC_BASE_URL":"SECRET"}}""".Replace("SECRET", Secret));
        Directory.CreateDirectory(Path.Combine(root, "gone"));
        new AgentProfileStore(file).Attach("Gone", "codex", Path.Combine(root, "gone"));
        Directory.Delete(Path.Combine(root, "gone"));

        var asked = 0;
        var presenter = new AgentAccountsPresenter(new AgentAccountStore(() => new AgentProfileStore(file)),
            findExecutable: (_, _) => { asked++; return Task.FromResult(default(RememberedApproval)); },
            checkStatus: (_, _, _, _) => throw new InvalidOperationException("Ran without an approval."));
        await presenter.LoadAsync();
        var work = presenter.Rows[0].Profile.Id;
        var gone = presenter.Rows[1].Profile.Id;
        await Until(() => !presenter.SignIns.Of(work).Checking && !presenter.SignIns.Of(gone).Checking, "Checks did not end.");

        var state = presenter.SignIns.Of(work);
        Expect(Shown(presenter.Rows[0], state) == "Needs approval of the program|Approve", Shown(presenter.Rows[0], state));
        Expect(state.Warning is { Summary: "Other settings can override this sign-in.", Details: [var sentence] } &&
            sentence == "Settings in this folder can replace or restrict this login: ANTHROPIC_BASE_URL, apiKeyHelper" &&
            !state.ToString().Contains(Secret, StringComparison.Ordinal), "Override warning: " + state.Warning);
        Expect(Shown(presenter.Rows[1], presenter.SignIns.Of(gone)) == "Folder missing|None" && asked == 1,
            "A missing folder must not be checked.");

        Expect(await AgentStatusSources.CheckStatus(AgentCatalog.BuiltIn.Find("claude")!,
            new ConfigDirectoryAccount(folders[0]), Approval, CancellationToken.None) is null,
            "A file that is not the approved one must not run.");
    }

    private static async Task CheckLimitAndStaleAsync(string root)
    {
        var (file, _) = Profiles(root, "A", "B", "C", "D", "E");
        var runs = new List<Run>();
        var running = 0;
        var most = 0;
        var presenter = new AgentAccountsPresenter(new AgentAccountStore(() => new AgentProfileStore(file)),
            findExecutable: (_, _) => Task.FromResult(new RememberedApproval(Approval)),
            checkStatus: async (_, account, _, cancellation) =>
            {
                var run = new Run(account, cancellation, new(TaskCreationOptions.RunContinuationsAsynchronously));
                lock (runs)
                {
                    runs.Add(run);
                    most = Math.Max(most, ++running);
                }
                try { return await run.Result.Task; }
                finally { lock (runs) running--; }
            });
        int Started() { lock (runs) return runs.Count; }
        AgentAccountRow Row(string name) => presenter.Rows.Single(row => row.Profile.Name == name);
        AgentSignIn State(string name) => presenter.SignIns.Of(Row(name).Profile.Id);
        string Folder(Run run) => Path.GetFileName(((ConfigDirectoryAccount)run.Account).Directory);
        void Answer(Run run, AgentSignInState state) => run.Result.TrySetResult(new(state));
        // Ends every check that is running or waiting.
        async Task DrainAsync()
        {
            await Until(() =>
            {
                lock (runs) foreach (var run in runs) Answer(run, AgentSignInState.SignedIn);
                lock (runs) return running == 0 && presenter.Rows.All(row => !presenter.SignIns.Of(row.Profile.Id).Checking);
            }, "Checks did not drain.");
        }

        await presenter.LoadAsync();
        await Until(() => Started() == 2, "Two checks must start.");
        await Task.Delay(100);
        Expect(Started() == 2 && presenter.Rows.All(row => presenter.SignIns.Of(row.Profile.Id).Checking),
            "More than two checks ran, or a waiting one claimed a state.");

        // Renaming drops the result of the running check and checks the new row again.
        var first = runs[0];
        var oldName = Folder(first);
        var renamed = Row(oldName).Profile;
        await presenter.RenameAsync(renamed, "Renamed");
        Expect(first.Cancellation.IsCancellationRequested && !runs[1].Cancellation.IsCancellationRequested,
            "Only the renamed check must be cancelled.");
        Answer(first, AgentSignInState.SignedOut);
        await Until(() => Started() == 3, "A free slot must be used.");
        Expect(presenter.SignIns.Of(renamed.Id).Checking, "A result for a renamed row was shown.");

        // Removing drops the running check of that profile.
        var second = runs[1];
        var removed = Row(Folder(second)).Profile;
        await presenter.RemoveAsync(removed);
        Expect(second.Cancellation.IsCancellationRequested, "The check of a removed account was not cancelled.");
        Answer(second, AgentSignInState.SignedIn);
        await DrainAsync();
        Expect(presenter.SignIns.Of(removed.Id) is { State: AgentSignInState.Unknown, Checking: false } && most == 2,
            "A result for a removed row was kept, or more than two checks ran.");

        // A reload drops running checks.
        var before = Started();
        await presenter.LoadAsync();
        await Until(() => Started() == before + 2, "Reload must check again.");
        var reloaded = runs.Skip(before).ToArray();
        await presenter.LoadAsync();
        Expect(reloaded.All(run => run.Cancellation.IsCancellationRequested), "Reload did not cancel.");
        var target = Folder(reloaded[0]) == oldName ? "Renamed" : Folder(reloaded[0]);
        foreach (var run in reloaded) Answer(run, AgentSignInState.SignedOut);
        await Until(() => Started() >= before + 4, "Reload must check again.");
        Expect(State(target).State != AgentSignInState.SignedOut, "A result for a reloaded row was shown.");
        await DrainAsync();
        Expect(presenter.Rows.All(row => Shown(row, presenter.SignIns.Of(row.Profile.Id)) == "Signed in|Start"), "Signed in.");

        // Starting a sign-in leaves the other profiles as they are.
        presenter.SignIns.SignInStarted(Row("Renamed"));
        Expect(Shown(Row("Renamed"), State("Renamed")) == "Not checked yet|Start|Check again after signing in." &&
            presenter.Rows.Where(row => row.Profile.Name != "Renamed")
                .All(row => Shown(row, presenter.SignIns.Of(row.Profile.Id)) == "Signed in|Start"), "Sign-in start.");

        // Leaving the page cancels everything, running or waiting.
        before = Started();
        await presenter.LoadAsync();
        await Until(() => Started() == before + 2, "Checks must start.");
        var leaving = runs.Skip(before).ToArray();
        presenter.Close();
        Expect(leaving.All(run => run.Cancellation.IsCancellationRequested), "Close did not cancel.");
        foreach (var run in leaving) Answer(run, AgentSignInState.SignedIn);
        await Until(() => { lock (runs) return running == 0; }, "Cancelled checks did not end.");
        await Task.Delay(100);
        Expect(Started() == before + 2 && presenter.Rows.All(row => presenter.SignIns.Of(row.Profile.Id) is
                { Checking: false } kept && kept.State == (row.Profile.Name == "Renamed"
                    ? AgentSignInState.Unknown : AgentSignInState.SignedIn)),
            "A closed page started or showed a check, or forgot a finished result.");
    }

    private static async Task CheckFailuresAsync(string root)
    {
        var (file, _) = Profiles(root, "Work");
        Func<Task<AgentStatusResult?>> answer = () => Task.FromResult<AgentStatusResult?>(null);
        var presenter = new AgentAccountsPresenter(new AgentAccountStore(() => new AgentProfileStore(file)),
            findExecutable: (_, _) => Task.FromResult(new RememberedApproval(Approval)),
            checkStatus: (_, _, _, _) => answer());
        await presenter.LoadAsync();
        var row = presenter.Rows.Single();
        async Task Shows(string text)
        {
            await Until(() => !presenter.SignIns.Of(row.Profile.Id).Checking, "The check did not end.");
            var shown = Shown(row, presenter.SignIns.Of(row.Profile.Id));
            Expect(shown == text, $"Expected '{text}', shown '{shown}'.");
        }

        await Shows("Needs approval of the program|Approve|The program changed since you approved it.");
        foreach (var (failure, reason) in new[]
        {
            (AgentStatusFailure.NotStarted, "The program could not be started."),
            (AgentStatusFailure.TimedOut, "The program did not answer in time."),
            (AgentStatusFailure.UnexpectedOutput, "The program gave an unexpected answer.")
        })
        {
            answer = () => Task.FromResult<AgentStatusResult?>(new(AgentSignInState.Unknown, failure));
            presenter.SignIns.Check(row);
            await Shows("Not checked yet|Start|" + reason);
        }
        answer = () => throw new IOException(Secret);
        presenter.SignIns.Check(row);
        await Shows("Not checked yet|Start|The check failed.");
        answer = () => Task.FromResult<AgentStatusResult?>(new(AgentSignInState.SignedOut));
        presenter.SignIns.Check(row);
        await Shows("Not signed in|SignIn");
        presenter.Close();
    }

    private static void CheckWarnings()
    {
        const string Override = "Other settings can override this sign-in.";
        const string Unchecked = "AL could not check all settings that affect this sign-in.";
        static string? Warning(AgentLoginSettings settings) =>
            new AgentSignIn(AgentSignInState.SignedIn, false, Settings: settings).Warning is { } warning
                ? warning.Summary + "\n" + string.Join('\n', warning.Details) : null;
        Expect(Warning(new([])) is null, "No finding, no warning.");
        Expect(Warning(new([], Unreadable: true)) == Unchecked + "\nThe login settings of this folder could not be checked.",
            "Unreadable account settings.");
        Expect(Warning(new([]) { ManagedOverrides = ["apiKeyHelper"] }) ==
            Override + "\nSettings managed on this computer can replace or restrict this login: apiKeyHelper", "Managed warning.");
        Expect(Warning(new([]) { ManagedUnreadable = true }) ==
            Unchecked + "\nThe settings managed on this computer could not be checked.", "Unreadable managed settings.");
        Expect(Warning(new(["a"], Unreadable: true) { ManagedOverrides = ["b", "c"] }) ==
            Override + "\nThe login settings of this folder could not be checked.\n" +
            "Settings in this folder can replace or restrict this login: a\n" +
            "Settings managed on this computer can replace or restrict this login: b, c", "All findings.");
    }

    // Every combination gives one state of the table and at most one action.
    private static void CheckStates()
    {
        static string State(AgentSignIn signIn, AgentAccountState account = AgentAccountState.Ready)
        {
            var status = AgentAccountStatus.Of(account, signIn);
            return $"{status.Word}|{status.Action}";
        }
        Expect(State(new(AgentSignInState.SignedIn, false)) == "Signed in|Start", "Signed in.");
        Expect(State(new(AgentSignInState.SignedOut, false)) == "Not signed in|SignIn", "Not signed in.");
        foreach (var note in new[] { AgentSignInNote.NotApproved, AgentSignInNote.ApprovalChanged })
            Expect(State(new(AgentSignInState.Unknown, false, note)) == "Needs approval of the program|Approve", "Approval.");
        foreach (var note in new[] { AgentSignInNote.None, AgentSignInNote.Failed, AgentSignInNote.SignInStarted })
            Expect(State(new(AgentSignInState.Unknown, false, note)) == "Not checked yet|Start", "Not checked: " + note);
        Expect(State(new(AgentSignInState.Unknown, true)) == "Checking…|Start", "Checking.");
        Expect(State(new(AgentSignInState.Unknown, true), AgentAccountState.FolderMissing) == "Folder missing|None",
            "A missing folder wins.");
        Expect(State(new(AgentSignInState.Unknown, false), AgentAccountState.UnknownAgent) == "Not checked yet|None",
            "An unknown agent cannot be started.");
    }

    // The approval of the page gives what a start would remember, and it runs nothing.
    private static async Task CheckApprovalAsync(string root)
    {
        var claude = AgentCatalog.BuiltIn.Find("claude")!;
        var tool = Path.Combine(root, "claude.exe");
        // A real program, so that it can be fingerprinted; nothing starts it.
        File.Copy(Environment.ProcessPath!, tool);
        var store = new RememberedApprovals(new CliApprovalStore(Path.Combine(root, "approvals.json")));
        async Task<CliApproval?> Find() =>
            (await AgentApprovals.FindRememberedAsync(claude, [root], [".EXE"], () => store, default)).Approval;

        var dialogs = new Questions();
        var said = new List<string>();
        var titles = new List<string>();
        var changes = new List<CliApprovalChange>();
        var accept = false;
        var found = true;
        var approval = new AgentProgramApproval(dialogs, (title, _, comparison) =>
        {
            titles.Add(title);
            changes.Add(comparison.Change);
            return Task.FromResult(accept);
        }, said.Add, () => true, adapter => found ? AgentExecutables.ForAdapter(adapter, tool) : null, () => store);

        Expect(!await approval.RunAsync(claude) && await Find() is null, "A cancelled review approved the program.");
        accept = true;
        Expect(await approval.RunAsync(claude) && (await Find())?.Candidate.FullPath == tool &&
            titles.All(title => title == "Approve Claude Code program") && said.Count == 0, "Approve.");

        File.AppendAllText(tool, "changed");
        Expect(await Find() is null, "A changed file must be approved again.");
        await CheckChangedRowAsync(root, claude, store);
        Expect(await approval.RunAsync(claude) && changes[^1] == CliApprovalChange.Changed && await Find() is not null,
            "Approve a changed file.");

        found = false;
        var reviews = titles.Count;
        Expect(!await approval.RunAsync(claude) && dialogs.Asked.SequenceEqual(["Locate Claude Code?"]) &&
            dialogs.Picks == 0 && titles.Count == reviews, "Declining to choose a program approves nothing.");
        dialogs.Confirm = true;
        Expect(!await approval.RunAsync(claude) && dialogs.Picks == 1 && titles.Count == reviews, "Nothing was chosen.");
        dialogs.Chosen = AgentExecutables.Chosen(tool);
        Expect(await approval.RunAsync(claude) && titles.Count == reviews + 1, "A chosen program is reviewed.");
    }

    // The row of an approved program that changed says so, and nothing runs it.
    private static async Task CheckChangedRowAsync(string root, IAgentAdapter claude, RememberedApprovals store)
    {
        var (file, _) = Profiles(Path.Combine(root, "row"), "Work");
        var presenter = new AgentAccountsPresenter(new AgentAccountStore(() => new AgentProfileStore(file)),
            findExecutable: (_, cancellation) =>
                AgentApprovals.FindRememberedAsync(claude, [root], [".EXE"], () => store, cancellation),
            checkStatus: (_, _, _, _) => throw new InvalidOperationException("Ran a changed program."));
        await presenter.LoadAsync();
        var row = presenter.Rows.Single();
        await Until(() => !presenter.SignIns.Of(row.Profile.Id).Checking, "The check did not end.");
        var shown = Shown(row, presenter.SignIns.Of(row.Profile.Id));
        Expect(shown == "Needs approval of the program|Approve|The program changed since you approved it.", shown);
        presenter.Close();
    }

    private sealed class Questions : IAgentStartDialogs
    {
        internal List<string> Asked { get; } = [];
        internal bool Confirm { get; set; }
        internal CliCandidate? Chosen { get; set; }
        internal int Picks { get; private set; }

        public Task<bool> ConfirmAsync(string title, string message, string action)
        {
            Asked.Add(title);
            return Task.FromResult(Confirm);
        }

        public Task<CliCandidate?> PickExecutableAsync()
        {
            Picks++;
            return Task.FromResult(Chosen);
        }

        public Task<string?> ReviewAsync(CliApprovalSnapshot snapshot, string folder) =>
            throw new InvalidOperationException("An approval has no folder.");

        public Task<string?> PickFolderAsync(string title, string? proposed = null) =>
            throw new InvalidOperationException("An approval has no folder.");
    }

    private static string Shown(AgentAccountRow row, AgentSignIn signIn)
    {
        var status = AgentAccountStatus.Of(row.State, signIn);
        return $"{status.Word}|{status.Action}" + (status.Reason is { } reason ? "|" + reason : "");
    }

    private static (string File, string[] Folders) Profiles(string root, params string[] names)
    {
        var file = Path.Combine(root, "store", "profiles.json");
        var store = new AgentProfileStore(file);
        var folders = names.Select(name => Directory.CreateDirectory(Path.Combine(root, name)).FullName).ToArray();
        for (var index = 0; index < names.Length; index++) store.Attach(names[index], "claude", folders[index]);
        return (file, folders);
    }

    private static async Task Until(Func<bool> condition, string failure)
    {
        for (var attempt = 0; !condition(); attempt++)
        {
            Expect(attempt < CheckLimits.Hang.TotalSeconds * 100, failure);
            await Task.Delay(10);
        }
    }

    private static void Expect(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
