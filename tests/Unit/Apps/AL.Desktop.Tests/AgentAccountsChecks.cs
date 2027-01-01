using AL.Agents;
using AL.Desktop;
using AL.Discovery;

internal static class AgentAccountsChecks
{
    internal static async Task RunAsync()
    {
        CheckSettingsEntry();
        var root = Directory.CreateTempSubdirectory("al-accounts-");
        // The account tests never run a remembered CLI.
        var remembered = AgentStatusSources.FindRemembered;
        AgentStatusSources.FindRemembered = (_, _) => Task.FromResult(default(RememberedApproval));
        var search = AgentDiscovery.Search;
        AgentDiscovery.Search = (_, _) => AgentDiscovery.Nothing;
        try
        {
            await CheckActionsAsync(Path.Combine(root.FullName, "actions"));
            await CheckOtherWindowAsync(Path.Combine(root.FullName, "windows"));
            await CheckDiscoveryAsync(Path.Combine(root.FullName, "discovery"));
            await CheckUnusableFileAsync(Path.Combine(root.FullName, "unusable"));
            await CheckStaleResultsAsync(Path.Combine(root.FullName, "stale"));
            await CheckHeldProgramAsync(Directory.CreateDirectory(Path.Combine(root.FullName, "held")).FullName);
            await CheckApprovalDuringCheckAsync(Path.Combine(root.FullName, "during"));
            await CheckClosedPageAsync(Path.Combine(root.FullName, "closed"));
            await AgentSignInStateChecks.RunAsync(Directory.CreateDirectory(Path.Combine(root.FullName, "sign-in")).FullName);
            root.Delete(recursive: true);
        }
        catch
        {
            Console.WriteLine("Agent account test folder kept: " + root.FullName);
            throw;
        }
        finally
        {
            AgentStatusSources.FindRemembered = remembered;
            AgentDiscovery.Search = search;
        }
        Console.WriteLine("PASS agent account actions, failures, other-window changes and stale results");
    }

    private static void CheckSettingsEntry()
    {
        foreach (var query in new[] { "agent", "claude", "codex", "account", "remove" })
            Expect(SettingsFieldCatalog.Find(query).Any(entry => entry.Target == new SettingsTarget("agents", "agents.accounts")),
                "Settings search must find the accounts page for: " + query);
        Expect(SettingsNavigation.Pages.Any(page => page.PageId == "agents") &&
            SettingsNavigation.IndexOf("agents") >= 0, "The accounts page needs a route.");
    }

    private static async Task CheckActionsAsync(string root)
    {
        var (file, existing, parent) = Folders(root);
        var presenter = Presenter(file);
        var changes = 0;
        presenter.ProfilesChanged += () => changes++;
        await presenter.LoadAsync();
        Expect(presenter.IsLoaded && presenter.CanAct && presenter.Rows.Count == 0 && changes == 0, "Empty load.");

        var attached = await presenter.AttachAsync("Work", "claude", existing);
        Expect(attached is { Succeeded: true } && changes == 1 && presenter.Rows.Single() is
            { AgentName: "Claude Code", State: AgentAccountState.Ready }, "Attach.");

        await Refused(presenter.AttachAsync("", "claude", existing), "1 to 64 characters");
        await Refused(presenter.AttachAsync("Other", "claude", Path.Combine(root, "nowhere")), "existing folder");
        await Refused(presenter.AttachAsync("Other", "claude", "relative"), "absolute folder");
        await Refused(presenter.AttachAsync("Other", "missing-agent", existing), "Unknown agent");
        await Refused(presenter.AttachAsync("work", "claude", parent), "already has this name");
        await Refused(presenter.AttachAsync("Other", "claude", existing), "already uses this folder");
        await Refused(presenter.CreateAsync("a\\b", "claude", parent), "folder name");
        await Refused(presenter.CreateAsync("Name.", "claude", parent), "folder name");
        await Refused(presenter.CreateAsync(" ", "claude", parent), "Enter a name");
        await Refused(presenter.CreateAsync("Fine", "claude", "relative"), "full path");
        await Refused(presenter.CreateAsync("existing", "codex", root), "new folder");
        Expect(changes == 1 && presenter.Rows.Count == 1 && presenter.CanAct, "A refused action changed the list.");

        var created = await presenter.CreateAsync(" Personal ", "codex", parent);
        var target = Path.Combine(parent, "Personal");
        Expect(created is { Succeeded: true } && Directory.Exists(target) && presenter.Rows.Count == 2 && changes == 2,
            "Create must make the previewed folder.");

        var work = presenter.Rows[0].Profile;
        await Refused(presenter.RenameAsync(work, "  "), "1 to 64 characters");
        Expect(await presenter.RenameAsync(work, "Team") is { Succeeded: true } &&
            presenter.Rows[0].Profile.Name == "Team" && changes == 3, "Rename.");

        Expect(await presenter.RemoveAsync(presenter.Rows[0].Profile) is { Succeeded: true } &&
            presenter.Rows.Count == 1 && Directory.Exists(existing) && changes == 4, "Removing must keep the folder.");

        // The first account of an agent is the default one, also for a page that is opened later.
        await presenter.CreateAsync("Second", "codex", parent);
        var second = presenter.Rows[1].Profile;
        Expect(presenter.OrderOf(presenter.Rows[0].Profile) is { IsDefault: true, IsLast: false } &&
            presenter.OrderOf(second) is { IsDefault: false, IsLast: true }, "The first account is the default.");
        Expect(await presenter.MoveAsync(second, -1) is { Succeeded: true } && presenter.Rows[0].Profile == second &&
            presenter.OrderOf(second).IsDefault && changes == 6, "Make default.");
        var reopened = Presenter(file);
        await reopened.LoadAsync();
        Expect(reopened.Rows[0].Profile == second && reopened.OrderOf(second).IsDefault, "The default must be saved.");
        // Another window moves an account further back than this page shows it.
        await presenter.CreateAsync("Third", "codex", parent);
        var third = presenter.Rows[^1].Profile;
        new AgentProfileStore(file).Move(second, int.MaxValue);
        Expect(await presenter.MakeDefaultAsync(second) is { Succeeded: true } &&
            new AgentProfileStore(file).List().First(profile => profile.AdapterId == "codex") == second,
            "Make default must not depend on the order that the page shows.");
        await presenter.RemoveAsync(third);
        await presenter.RemoveAsync(second);
        changes = 4;

        Directory.Delete(target);
        await presenter.LoadAsync();
        Expect(presenter.Rows.Single().State == AgentAccountState.FolderMissing, "A missing folder must be shown.");
        var older = new AgentAccountsPresenter(Access(file), new AgentCatalog([AgentCatalog.BuiltIn.Find("claude")!]));
        await older.LoadAsync();
        Expect(older.Rows.Single() is { State: AgentAccountState.UnknownAgent, AgentName: "codex" },
            "An agent unknown to this version must be shown.");

        using (new FileStream(file + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None))
            await Refused(presenter.RenameAsync(presenter.Rows[0].Profile, "Locked"), "Another program");
        Expect(presenter.CanAct && presenter.Problem is null, "A lock timeout must allow a retry.");
    }

    private static async Task CheckOtherWindowAsync(string root)
    {
        var (file, existing, parent) = Folders(root);
        var presenter = Presenter(file);
        var other = new AgentProfileStore(file);
        other.Attach("Work", "claude", existing);
        await presenter.LoadAsync();
        var seen = presenter.Rows.Single().Profile;

        var renamed = other.Rename(seen, "Changed elsewhere");
        await Refused(presenter.RenameAsync(seen, "Mine"), "changed in another window");
        await Refused(presenter.RemoveAsync(seen), "changed in another window");
        await Refused(presenter.MoveAsync(seen, 1), "changed in another window");
        Expect(other.List().Single() == renamed, "A stale action overwrote another window.");

        var changes = 0;
        presenter.ProfilesChanged += () => changes++;
        await presenter.LoadAsync();
        Expect(presenter.Rows.Single().Profile == renamed && changes == 1, "Reload must show and announce the change.");

        other.Attach("Second", "claude", parent);
        other.Remove(renamed);
        Expect(await presenter.RemoveAsync(renamed) is { Succeeded: true } &&
            presenter.Rows.Single().Profile.Name == "Second", "A profile that is already gone counts as removed.");
    }

    // The status command runs only for the approved file, and the file cannot change between the two.
    private static async Task CheckHeldProgramAsync(string root)
    {
        var tool = Path.Combine(root, "claude.exe");
        // A real program, so that it can be fingerprinted; nothing starts it.
        File.Copy(Environment.ProcessPath!, tool);
        var approval = CliDiscovery.Approve(
            CliDiscovery.PrepareApproval(CliDiscovery.ManualCandidate("claude", tool)!, [], [])!, [], [])!;
        var runs = 0;
        Task<string?> RunAsync(Action meanwhile) => AgentStatusSources.WhileApprovedAsync(approval, () =>
        {
            runs++;
            meanwhile();
            return Task.FromResult("ran");
        });

        Expect(await RunAsync(() =>
        {
            foreach (var change in new Action[] { () => File.AppendAllText(tool, "changed"), () => File.Delete(tool),
                         () => File.Move(tool, tool + ".old") })
                try
                {
                    change();
                    throw new InvalidOperationException("The approved program changed before it ran.");
                }
                catch (IOException) { }
        }) == "ran" && runs == 1, "The approved program.");
        File.AppendAllText(tool, "changed");
        Expect(await RunAsync(() => { }) is null && runs == 1, "A changed program ran.");
        File.Delete(tool);
        Expect(await RunAsync(() => { }) is null && runs == 1, "A missing program ran.");
    }

    // Another page approves the program while the check of this one has already found no approval.
    private static async Task CheckApprovalDuringCheckAsync(string root)
    {
        var (file, existing, _) = Folders(root);
        new AgentProfileStore(file).Attach("Work", "claude", existing);
        var lookups = new List<TaskCompletionSource<RememberedApproval>>();
        var presenter = new AgentAccountsPresenter(Access(file),
            findExecutable: (_, _) =>
            {
                lookups.Add(new(TaskCreationOptions.RunContinuationsAsynchronously));
                return lookups[^1].Task;
            },
            checkStatus: (_, _, _, _) => Task.FromResult<AgentStatusResult?>(new(AgentSignInState.SignedIn)));
        async Task Until(Func<bool> condition, string failure)
        {
            for (var attempt = 0; !condition(); attempt++)
            {
                Expect(attempt < CheckLimits.Hang.TotalSeconds * 100, failure);
                await Task.Delay(10);
            }
        }

        await presenter.LoadAsync();
        var id = presenter.Rows.Single().Profile.Id;
        await Until(() => lookups.Count == 1, "No lookup.");
        presenter.CheckApproved("claude");
        lookups[0].SetResult(default);
        await Until(() => lookups.Count == 2, "The running check was not replaced.");
        lookups[1].SetResult(new(AgentSignInStateChecks.Approval));
        await Until(() => presenter.SignIns.Idle, "The checks did not end.");
        Expect(presenter.SignIns.Of(id) is { State: AgentSignInState.SignedIn, Note: AgentSignInNote.None },
            "The answer from before the approval stayed.");
        presenter.Close();
    }

    // Settings keeps a closed page: changes made elsewhere must neither run a program for it nor be lost.
    private static async Task CheckClosedPageAsync(string root)
    {
        var (file, existing, parent) = Folders(root);
        var other = new AgentProfileStore(file);
        other.Attach("Work", "claude", existing);
        var runs = 0;
        var approved = false;
        var presenter = new AgentAccountsPresenter(Access(file),
            findExecutable: (_, _) => Task.FromResult(new RememberedApproval(approved ? AgentSignInStateChecks.Approval : null)),
            checkStatus: (_, _, _, _) =>
            {
                Interlocked.Increment(ref runs);
                return Task.FromResult<AgentStatusResult?>(new(AgentSignInState.SignedIn));
            },
            search: (_, known) => new(known.Count == 1 ? [new("claude", parent, "Found", false)] : [], []));
        async Task SettleAsync()
        {
            for (var attempt = 0; presenter.Rows.Any(row => presenter.SignIns.Of(row.Profile.Id).Checking); attempt++)
            {
                Expect(attempt < CheckLimits.Hang.TotalSeconds * 100, "The checks did not end.");
                await Task.Delay(10);
            }
        }

        // An open page follows an account that another window attached, and stops offering its folder.
        await presenter.LoadAsync();
        await SettleAsync();
        Expect(presenter.Discovery.Accounts.Count == 1, "The folder is offered.");
        other.Attach("Second", "claude", parent);
        await presenter.RefreshAsync();
        Expect(presenter.Rows.Count == 2 && presenter.Discovery.Accounts.Count == 0,
            "A folder that became an account is still offered.");
        await SettleAsync();

        presenter.Close();
        approved = true;
        other.Rename(other.List()[0], "Renamed elsewhere");
        other.Move(other.List()[1], int.MinValue);
        await presenter.RefreshAsync();
        presenter.CheckApproved("claude");
        presenter.CheckAgain("claude");
        await Task.Delay(100);
        Expect(runs == 0 && presenter.Rows.All(row => !presenter.SignIns.Of(row.Profile.Id).Checking),
            "A closed page ran a status command.");

        await presenter.LoadAsync();
        await SettleAsync();
        Expect(runs == 2 && presenter.Rows[0].Profile.Name == "Second", "A page that is shown again loads and checks.");
        presenter.Close();
    }

    private static async Task CheckDiscoveryAsync(string root)
    {
        var (file, existing, _) = Folders(root);
        var searches = 0;
        Exception? failure = null;
        var presenter = new AgentAccountsPresenter(Access(file), search: (_, known) =>
        {
            searches++;
            return failure is null ? new(known.Count == 0 ? [new("claude", existing, "Default", true)] : [], [new("codex", "Codex", null)])
                : throw failure;
        });
        presenter.Shown = false;
        await presenter.LoadAsync();
        Expect(searches == 0 && presenter.Discovery == AgentDiscovery.Nothing, "A hidden page searched the computer.");
        presenter.Shown = true;
        await presenter.LoadAsync();
        var found = presenter.Discovery.Accounts.Single();
        Expect(await presenter.AttachAsync(found.SuggestedName, found.AdapterId, found.Directory) is { Succeeded: true } &&
            presenter.Discovery is { Accounts.Count: 0, Installations.Count: 1 }, "An added account must not be offered again.");
        failure = new UnauthorizedAccessException();
        await presenter.LoadAsync();
        Expect(presenter.CanAct && presenter.Rows.Count == 1 && presenter.Discovery == AgentDiscovery.Nothing,
            "A failed search must not affect the saved accounts.");
    }

    private static async Task CheckUnusableFileAsync(string root)
    {
        var (file, existing, parent) = Folders(root);
        var presenter = Presenter(file);
        new AgentProfileStore(file).Attach("Work", "claude", existing);
        var valid = File.ReadAllText(file);
        await presenter.LoadAsync();

        foreach (var (content, reason) in new[] { ("{", "damaged"), ("""{"version":999,"profiles":[]}""", "unsupported") })
        {
            File.WriteAllText(file, valid);
            await presenter.LoadAsync();
            var seen = presenter.Rows.Single().Profile;
            File.WriteAllText(file, content);
            await Refused(presenter.RenameAsync(seen, "Mine"), reason);
            Expect(!presenter.CanAct && presenter.Problem!.Contains(reason, StringComparison.Ordinal),
                "A file broken between load and action must disable the actions.");
            Expect(await presenter.AttachAsync("Other", "claude", parent) is null &&
                await presenter.RemoveAsync(seen) is null, "Disabled actions ran.");
            await presenter.LoadAsync();
            Expect(!presenter.CanAct && presenter.Rows.Count == 0, "Loading an unusable file.");
            Expect(File.ReadAllText(file) == content, "An unusable file was overwritten.");
        }
        File.WriteAllText(file, valid);
        await presenter.LoadAsync();
        Expect(presenter.CanAct && presenter.Rows.Count == 1, "Reload after repair.");
    }

    private static async Task CheckStaleResultsAsync(string root)
    {
        var (file, existing, parent) = Folders(root);
        var held = new Queue<(Action Work, TaskCompletionSource Done)>();
        var presenter = new AgentAccountsPresenter(new AgentAccountStore(() => new AgentProfileStore(file), work =>
        {
            var done = new TaskCompletionSource();
            held.Enqueue((work, done));
            return done.Task;
        }));
        var shown = 0;
        var announced = 0;
        presenter.Changed += () => shown++;
        presenter.ProfilesChanged += () => announced++;
        void Release()
        {
            var (work, done) = held.Dequeue();
            try { work(); done.SetResult(); }
            catch (Exception failure) { done.SetException(failure); }
        }

        var load = presenter.LoadAsync();
        presenter.Close();
        Release();
        await load;
        Expect(!presenter.IsLoaded && shown == 0, "A load that finished after close was shown.");

        var first = presenter.LoadAsync();
        new AgentProfileStore(file).Attach("Early", "claude", existing);
        var second = presenter.LoadAsync();
        var (firstWork, firstDone) = held.Dequeue();
        Release();
        await second;
        firstWork();
        firstDone.SetResult();
        await first;
        Expect(presenter.Rows.Count == 1 && shown == 1, "An older load replaced a newer one.");

        var attach = presenter.AttachAsync("Late", "claude", parent);
        Expect(presenter.IsBusy && !presenter.CanAct, "A running action must block the next one.");
        presenter.Close();
        Release();
        Expect(await attach is null && announced == 1 && !presenter.IsBusy && held.Count == 0 && presenter.Rows.Count == 1,
            "An action finished after close must only announce the change.");

        var reopen = presenter.LoadAsync();
        Release();
        await reopen;
        var rename = presenter.RenameAsync(presenter.Rows[0].Profile, "Renamed");
        var reload = presenter.LoadAsync();
        var (renameWork, renameDone) = held.Dequeue();
        Release();
        await reload;
        renameWork();
        renameDone.SetResult();
        Release();
        Expect(await rename is null && presenter.Rows[0].Profile.Name == "Renamed",
            "A result overtaken by a reload must not be reported, but the list must be current.");

        var failing = presenter.AttachAsync("", "claude", parent);
        presenter.Close();
        Release();
        Expect(await failing is null && presenter.Problem is null, "A stale failure was reported.");
    }

    private static (string File, string Existing, string Parent) Folders(string root)
    {
        var existing = Directory.CreateDirectory(Path.Combine(root, "existing")).FullName;
        var parent = Directory.CreateDirectory(Path.Combine(root, "parent")).FullName;
        return (Path.Combine(root, "store", "profiles.json"), existing, parent);
    }

    private static AgentAccountStore Access(string file) => new(() => new AgentProfileStore(file));

    private static AgentAccountsPresenter Presenter(string file) => new(Access(file));

    private static async Task Refused(Task<AgentActionOutcome?> action, string reason)
    {
        var outcome = await action;
        Expect(outcome is { Succeeded: false } && outcome.Error!.Contains(reason, StringComparison.Ordinal) &&
            !outcome.Error.Contains("Parameter", StringComparison.Ordinal),
            $"Expected a refusal about '{reason}', received '{outcome?.Error}'.");
    }

    private static void Expect(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
