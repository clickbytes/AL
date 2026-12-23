using AL.Agents;
using AL.Desktop;
using AL.Discovery;

/// <summary>The sign-in state of the accounts page, with a stand-in for the status command.</summary>
internal static class AgentSignInStateChecks
{
    private const string Secret = "value-that-must-not-appear";

    private sealed record Run(AgentAccount Account, CancellationToken Cancellation,
        TaskCompletionSource<AgentStatusResult?> Result);

    private static readonly CliApproval Approval = new(
        new CliCandidate("claude", "Claude Code", @"C:\al-tests-absent\claude.exe", CliSource.Manual, null, null,
            CliFileKind.NativeExecutable),
        new CliFileIdentity(1, DateTime.UnixEpoch, "00"));

    internal static async Task RunAsync(string root)
    {
        await CheckNotApprovedAsync(Directory.CreateDirectory(Path.Combine(root, "unapproved")).FullName);
        await CheckLimitAndStaleAsync(Directory.CreateDirectory(Path.Combine(root, "stale")).FullName);
        await CheckFailuresAsync(Directory.CreateDirectory(Path.Combine(root, "failures")).FullName);
        CheckWarnings();
        Console.WriteLine("PASS agent sign-in checks: two at a time, stale results, override names and unknown reasons");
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
            findExecutable: (_, _) => { asked++; return Task.FromResult<CliApproval?>(null); },
            checkStatus: (_, _, _, _) => throw new InvalidOperationException("Ran without an approval."));
        await presenter.LoadAsync();
        var work = presenter.Rows[0].Profile.Id;
        var gone = presenter.Rows[1].Profile.Id;
        await Until(() => !presenter.SignIns.Of(work).Checking && !presenter.SignIns.Of(gone).Checking, "Checks did not end.");

        var state = presenter.SignIns.Of(work);
        Expect(state.Text == "Sign-in state unknown. Start this agent once to approve its CLI.", state.Text);
        Expect(state.Warning == "Settings in this folder can replace or restrict this login: ANTHROPIC_BASE_URL, apiKeyHelper" &&
            !state.ToString().Contains(Secret, StringComparison.Ordinal), "Override warning: " + state.Warning);
        Expect(presenter.SignIns.Of(gone).Text == "Sign-in state unknown. The folder is unavailable." && asked == 1,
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
            findExecutable: (_, _) => Task.FromResult<CliApproval?>(Approval),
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

        // Detaching drops the running check of that profile.
        var second = runs[1];
        var detached = Row(Folder(second)).Profile;
        await presenter.DetachAsync(detached);
        Expect(second.Cancellation.IsCancellationRequested, "A detached check was not cancelled.");
        Answer(second, AgentSignInState.SignedIn);
        await DrainAsync();
        Expect(presenter.SignIns.Of(detached.Id) is { State: AgentSignInState.Unknown, Checking: false } && most == 2,
            "A result for a detached row was kept, or more than two checks ran.");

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
        Expect(presenter.Rows.All(row => presenter.SignIns.Of(row.Profile.Id).Text == "Signed in"), "Signed in.");

        // Starting a sign-in leaves the other profiles as they are.
        presenter.SignIns.SignInStarted(Row("Renamed"));
        Expect(State("Renamed").Text == "Sign-in state unknown. Check again after signing in." &&
            presenter.Rows.Where(row => row.Profile.Name != "Renamed")
                .All(row => presenter.SignIns.Of(row.Profile.Id).Text == "Signed in"), "Sign-in start.");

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
        Expect(Started() == before + 2 &&
            presenter.Rows.All(row => presenter.SignIns.Of(row.Profile.Id).State == AgentSignInState.Unknown),
            "A closed page started or showed a check.");
    }

    private static async Task CheckFailuresAsync(string root)
    {
        var (file, _) = Profiles(root, "Work");
        Func<Task<AgentStatusResult?>> answer = () => Task.FromResult<AgentStatusResult?>(null);
        var presenter = new AgentAccountsPresenter(new AgentAccountStore(() => new AgentProfileStore(file)),
            findExecutable: (_, _) => Task.FromResult<CliApproval?>(Approval),
            checkStatus: (_, _, _, _) => answer());
        await presenter.LoadAsync();
        var row = presenter.Rows.Single();
        async Task Shows(string text)
        {
            await Until(() => !presenter.SignIns.Of(row.Profile.Id).Checking, "The check did not end.");
            var shown = presenter.SignIns.Of(row.Profile.Id).Text;
            Expect(shown == text, $"Expected '{text}', shown '{shown}'.");
        }

        await Shows("Sign-in state unknown. The CLI changed. Start this agent once to approve it again.");
        foreach (var (failure, reason) in new[]
        {
            (AgentStatusFailure.NotStarted, "The CLI could not be started."),
            (AgentStatusFailure.TimedOut, "The CLI did not answer in time."),
            (AgentStatusFailure.UnexpectedOutput, "The CLI gave an unexpected answer.")
        })
        {
            answer = () => Task.FromResult<AgentStatusResult?>(new(AgentSignInState.Unknown, failure));
            presenter.SignIns.Check(row);
            await Shows("Sign-in state unknown. " + reason);
        }
        answer = () => throw new IOException(Secret);
        presenter.SignIns.Check(row);
        await Shows("Sign-in state unknown. The check failed.");
        answer = () => Task.FromResult<AgentStatusResult?>(new(AgentSignInState.SignedOut));
        presenter.SignIns.Check(row);
        await Shows("Signed out");
        presenter.Close();
    }

    private static void CheckWarnings()
    {
        static string? Warning(AgentLoginSettings settings) =>
            new AgentSignIn(AgentSignInState.SignedIn, false, Settings: settings).Warning;
        Expect(Warning(new([])) is null, "No finding, no warning.");
        Expect(Warning(new([], Unreadable: true)) == "The login settings of this folder could not be checked.",
            "Unreadable account settings.");
        Expect(Warning(new([]) { ManagedOverrides = ["apiKeyHelper"] }) ==
            "Settings managed on this computer can replace or restrict this login: apiKeyHelper", "Managed warning.");
        Expect(Warning(new([]) { ManagedUnreadable = true }) ==
            "The settings managed on this computer could not be checked.", "Unreadable managed settings.");
        Expect(Warning(new(["a"], Unreadable: true) { ManagedOverrides = ["b", "c"] }) ==
            "The login settings of this folder could not be checked.\n" +
            "Settings in this folder can replace or restrict this login: a\n" +
            "Settings managed on this computer can replace or restrict this login: b, c", "All findings.");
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
            Expect(attempt < 500, failure);
            await Task.Delay(10);
        }
    }

    private static void Expect(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
