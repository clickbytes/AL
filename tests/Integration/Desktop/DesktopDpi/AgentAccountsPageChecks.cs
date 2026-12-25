using System.Diagnostics;
using System.Reflection;
using AL.Agents;
using AL.Desktop;
using AL.Discovery;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

internal static class AgentAccountsPageChecks
{
    internal static void Run(Action<Window, double> setScaling)
    {
        var file = AgentProfileLocation.Resolve();
        if (!file.StartsWith(Path.GetTempPath(), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The accounts page test requires an isolated profile file.");
        var root = Directory.CreateTempSubdirectory("al-accounts-page-");
        var previous = SynchronizationContext.Current;
        // Store calls finish on another thread; their results must return to the UI thread.
        SynchronizationContext.SetSynchronizationContext(new AvaloniaSynchronizationContext());
        var remembered = AgentStatusSources.FindRemembered;
        var status = AgentStatusSources.CheckStatus;
        var search = AgentDiscovery.Search;
        var settings = AgentSignInChecks.ReadSettings;
        StandIn();
        // Stand-ins for the managed settings, so that those of this computer are never read.
        var machine = new AgentMachineSettings(Path.Combine(root.FullName, "machine"),
            (hive, _, _) => hive == AgentRegistryHive.LocalMachine ? """{"forceLoginOrgUUID":"never-shown"}""" : null);
        AgentSignInChecks.ReadSettings = (adapter, account) => AgentLoginSettings.Read(adapter, account, machine);
        // A stand-in for the Codex program: it can be fingerprinted and approved, and nothing starts it.
        var tools = Directory.CreateDirectory(Path.Combine(root.FullName, "tools")).FullName;
        var tool = Path.Combine(tools, "codex.exe");
        File.Copy(Environment.ProcessPath!, tool);
        var offered = Directory.CreateDirectory(Path.Combine(root.FullName, "offered-folder-with-a-long-name-0123456789-abcdefghij")).FullName;
        AgentDiscovery.Search = (_, known) => firstUse?.Invoke(known) ?? new(
            known.Any(profile => ((ConfigDirectoryAccount)profile.Account).Directory == offered) ? []
                : [new("codex", offered, "Offered", true)],
            [new("claude", "Claude Code", Path.Combine(offered, "claude.exe")), new("codex", "Codex", null)]);
        var window = new TerminalWindow(true)
        {
            Width = 900, Height = 580, StartLookup = adapter => noProgram ? null : AgentExecutables.ForAdapter(adapter, tool)
        };
        try
        {
            var longName = "Contoso delivery account with a very long name 0123456789 abcdef";
            var deep = Directory.CreateDirectory(Path.Combine(root.FullName,
                "a-rather-long-folder-name-without-any-space-at-all-0123456789", "another-long-segment-of-the-path-0123456789")).FullName;
            var gone = Directory.CreateDirectory(Path.Combine(root.FullName, "gone")).FullName;
            File.WriteAllText(Path.Combine(deep, "settings.json"),
                """{"apiKeyHelper":"never-shown","env":{"ANTHROPIC_API_KEY":"never-shown","CLAUDE_CODE_USE_BEDROCK":"1"}}""");
            var store = new AgentProfileStore(file);
            store.Attach(longName, "claude", deep);
            store.Attach("Missing", "codex", gone);
            Directory.Delete(gone);

            window.Show();
            var page = OpenPage(window);
            CheckLayout(window, page, setScaling);
            CheckKeyboard(window, page, root.FullName);
            CheckSignIn(window, page);
            CheckDiscovery(window, page);
            CheckHiddenPage(window, page);
            CheckUnusableFile(window, file);
            Capture(window, page, setScaling);
            foreach (var profile in store.List()) store.Remove(profile);
            CheckFirstUse(window, page, root.FullName);
            foreach (var profile in store.List()) store.Remove(profile);
            CheckStates(window, page, root.FullName, tool, setScaling);
            foreach (var profile in store.List()) store.Remove(profile);
            window.Close();
            root.Delete(recursive: true);
        }
        catch
        {
            window.Close();
            Console.WriteLine($"Accounts page test files kept: {root.FullName} and {file}");
            throw;
        }
        finally
        {
            AgentStatusSources.FindRemembered = remembered;
            AgentStatusSources.CheckStatus = status;
            AgentDiscovery.Search = search;
            AgentSignInChecks.ReadSettings = settings;
            firstUse = null;
            SynchronizationContext.SetSynchronizationContext(previous);
        }
        Console.WriteLine("PASS agent accounts page at 100%, 150% and 200%, keyboard, names and unusable file");
    }

    // While set, a started check stays unanswered until it is cancelled.
    private static List<CancellationToken>? held;

    // While set, Codex needs the real remembered approval of the stand-in program in that folder.
    private static string? approvalTools;
    private static int fixtureRuns;

    // Ends the checks of the account whose check stays unanswered otherwise.
    private static TaskCompletionSource answerBusy = new();
    // While set, the start finds no program on this computer.
    private static bool noProgram;

    // No CLI runs: the folder name decides the answer. The page keeps both stand-ins it was opened with.
    private static void StandIn()
    {
        var approval = new CliApproval(new CliCandidate("claude", "Claude Code", @"C:\al-tests-absent\claude.exe",
            CliSource.Manual, null, null, CliFileKind.NativeExecutable), new CliFileIdentity(1, DateTime.UnixEpoch, "00"));
        AgentStatusSources.FindRemembered = (adapter, cancellation) => approvalTools is { } tools && adapter.Id == "codex"
            ? AgentApprovals.FindRememberedAsync(adapter, [tools], [".EXE"], RememberedApprovals.Open, cancellation)
            : Task.FromResult(new RememberedApproval(approval));
        AgentStatusSources.CheckStatus = (adapter, account, approved, cancellation) =>
        {
            if (approvalTools is not null && adapter.Id == "codex") fixtureRuns++;
            var name = Path.GetFileName(((ConfigDirectoryAccount)account).Directory);
            if (name == "held" && held is null)
                return AnswerWhenAskedAsync(answerBusy.Task, cancellation);
            if (held is { } pending)
            {
                lock (pending) pending.Add(cancellation);
                var unanswered = new TaskCompletionSource<AgentStatusResult?>();
                cancellation.Register(() => unanswered.TrySetCanceled(cancellation));
                return unanswered.Task;
            }
            return Task.FromResult<AgentStatusResult?>(name switch
            {
                "typed" or "signed-out" => new(AgentSignInState.SignedOut),
                "Fresh" or "late" => new(AgentSignInState.Unknown, AgentStatusFailure.TimedOut),
                _ => new(AgentSignInState.SignedIn)
            });
        };
    }

    private static async Task<AgentStatusResult?> AnswerWhenAskedAsync(Task answer, CancellationToken cancellation)
    {
        await answer.WaitAsync(cancellation);
        return new(AgentSignInState.SignedIn);
    }

    private static void CheckHiddenPage(TerminalWindow window, AgentAccountsView page)
    {
        var settings = window.GetVisualDescendants().OfType<SettingsView>().Single();
        // A check that is still on its way would be counted as one of the reload.
        Wait(window, () => page.ChecksIdle, "The earlier checks did not end.");
        var pending = held = [];
        int Started() { lock (pending) return pending.Count; }
        Click(window, Find<Button>(page, "AgentReload"));
        Wait(window, () => Started() == 2, "Reload must start two checks.");
        settings.NavigateTo(new("themes"));
        Flush(window);
        Wait(window, () => pending.Take(2).All(token => token.IsCancellationRequested),
            "Leaving the accounts page did not cancel the checks.");
        Thread.Sleep(100);
        Flush(window);
        if (Started() != 2) throw new InvalidOperationException("A hidden page started a check.");
        held = null;
        settings.NavigateTo(new("agents"));
        Wait(window, () => State(Rows(page)[0]) == "Signed in" && State(Rows(page)[1]) == "Not signed in",
            "Showing the page again did not check.");
    }

    // The rows are: signed in with overridden settings, signed out, and a check that timed out.
    private static void CheckSignIn(TerminalWindow window, AgentAccountsView page)
    {
        var signedIn = Rows(page)[0];
        var signedOut = Rows(page)[1];
        var late = Rows(page)[2];
        Wait(window, () => State(signedIn) == "Signed in" && State(signedOut) == "Not signed in" &&
            State(late) == "Not checked yet", "The states are not shown.");
        if (Part<TextBlock>(late, "AgentSignInReason_").Text != "The program did not answer in time." ||
            Part<TextBlock>(signedIn, "AgentSignInReason_").IsVisible)
            throw new InvalidOperationException("Only an unchecked account says why.");
        CheckWarning(window, page, signedIn);
        if (!AutomationProperties.GetName(signedIn)!.Contains("Signed in", StringComparison.Ordinal))
            throw new InvalidOperationException("The row name does not state the sign-in.");
        ExpectNames(page);
        var captions = Rows(page).Select(MainCaption).ToArray();
        if (!captions.SequenceEqual(["Start", "Sign in", "Start"]))
            throw new InvalidOperationException("The main buttons are wrong: " + string.Join(", ", captions));
        if (!Texts(late).Contains("?") || Texts(signedIn).Contains("?") || Texts(signedOut).Contains("?"))
            throw new InvalidOperationException("The unknown state has no mark of its own.");

        var started = new List<Guid>();
        var elsewhere = new List<Guid>();
        var signIns = new List<Guid>();
        var opened = new List<string>();
        var real = page.Dialogs;
        page.Dialogs = real with
        {
            Start = id => { started.Add(id); return Task.CompletedTask; },
            StartElsewhere = id => { elsewhere.Add(id); return Task.CompletedTask; },
            SignIn = id => { signIns.Add(id); return Task.FromResult(true); },
            OpenFolder = opened.Add
        };
        Part<Button>(signedIn, "AgentMain_").Focus(NavigationMethod.Tab);
        Press(window, Key.Enter, PhysicalKey.Enter);
        Wait(window, () => started.SequenceEqual([signedIn.Row.Profile.Id]), "A signed-in account does not start.");

        // The menu opens from More, and every action of the account is in it.
        Press(window, Key.Tab, PhysicalKey.Tab);
        var more = Part<Button>(signedIn, "AgentMore_");
        if (!more.IsFocused) throw new InvalidOperationException("Tab did not reach More.");
        Press(window, Key.Enter, PhysicalKey.Enter);
        var headers = Items(signedIn).Select(item => (string)item.Header!).ToArray();
        if (!headers.SequenceEqual(["Start in another folder…", "Sign in again", "Check again", "Open folder", "Rename",
                "Make default for Claude Code", "Move up", "Move down", "Remove account…"]))
            throw new InvalidOperationException("The menu is wrong: " + string.Join(" | ", headers));
        Press(window, Key.Escape, PhysicalKey.Escape);
        // The focus comes back in a later turn of the dispatcher.
        Wait(window, () => !Menu(signedIn).IsOpen && more.IsFocused, "Escape must close the menu and return to More.");
        ChooseByKeyboard(window, signedIn, "AgentMenuStartElsewhere");
        Wait(window, () => elsewhere.SequenceEqual([signedIn.Row.Profile.Id]), "Start in another folder did not start.");
        ChooseByKeyboard(window, signedIn, "AgentMenuOpenFolder");
        Wait(window, () => opened.SequenceEqual([signedIn.Row.Folder]), "Open folder did not open the folder.");

        var host = AlDialogHost.For(window);
        ChooseByKeyboard(window, signedIn, "AgentMenuSignIn");
        Wait(window, () => host.IsOpen, "Signing in again did not ask.");
        if (!Texts(host.Surface!).Any(text => text.Contains("replaces the stored login", StringComparison.Ordinal)))
            throw new InvalidOperationException("The question does not say that the login is replaced.");
        Press(window, Key.Escape, PhysicalKey.Escape);
        if (host.IsOpen || signIns.Count != 0 || !more.IsFocused || State(signedIn) != "Signed in")
            throw new InvalidOperationException("Cancelling the question must change nothing.");
        ChooseByKeyboard(window, signedIn, "AgentMenuSignIn");
        Wait(window, () => host.IsOpen, "Signing in again did not ask.");
        var accept = host.Surface!.GetVisualDescendants().OfType<Button>().Single(button => !button.IsCancel);
        accept.Focus(NavigationMethod.Tab);
        Press(window, Key.Enter, PhysicalKey.Enter);
        Wait(window, () => signIns.SequenceEqual([signedIn.Row.Profile.Id]) && State(signedIn) == "Not checked yet" &&
            Part<TextBlock>(signedIn, "AgentSignInReason_").Text == "Check again after signing in.", "Sign in did not start.");
        if (State(signedOut) != "Not signed in") throw new InvalidOperationException("Another profile changed.");
        ChooseByKeyboard(window, signedIn, "AgentMenuCheck");
        Wait(window, () => State(signedIn) == "Signed in", "Check did not run again.");

        Click(window, Part<Button>(signedOut, "AgentMain_"));
        Wait(window, () => !host.IsOpen && signIns.Count == 2, "A signed-out account must sign in without a question.");
        Choose(window, signedOut, "AgentMenuCheck");
        Wait(window, () => State(signedOut) == "Not signed in", "Check did not run again.");
        page.Dialogs = real;

        CheckOrder(window, page);
    }

    private static void CheckWarning(Window window, AgentAccountsView page, AgentAccountRowView row)
    {
        var summary = Part<TextBlock>(row, "AgentSignInWarning_");
        var details = Part<TextBlock>(row, "AgentSignInDetails_");
        var toggle = Part<Button>(row, "AgentDetails_");
        if (summary.Text != "Other settings can override this sign-in." || details.IsVisible ||
            summary.Bounds.Height > toggle.Bounds.Height)
            throw new InvalidOperationException($"A warning must take one line: {summary.Text} {summary.Bounds}");
        Click(window, toggle);
        if (!details.IsVisible || details.Text !=
                "Settings in this folder can replace or restrict this login: ANTHROPIC_API_KEY, CLAUDE_CODE_USE_BEDROCK, apiKeyHelper\n" +
                "Settings managed on this computer can replace or restrict this login: forceLoginOrgUUID" ||
            Texts(page).Any(text => text.Contains("never-shown", StringComparison.Ordinal)))
            throw new InvalidOperationException("The warning details are wrong: " + details.Text);
        Click(window, toggle);
        if (details.IsVisible) throw new InvalidOperationException("Details did not close.");
    }

    // The first account of an agent is the default one. Leaves the order as it was.
    private static void CheckOrder(TerminalWindow window, AgentAccountsView page)
    {
        var first = Rows(page)[0];
        var second = Rows(page)[1];
        string[] Saved() => [.. new AgentProfileStore(AgentProfileLocation.Resolve()).List().Select(profile => profile.Name)];
        var before = Saved();
        bool IsDefault(AgentAccountRowView row) => Part<TextBlock>(row, "AgentDescription_").Text!
            .EndsWith("Default for " + row.Row.AgentName, StringComparison.Ordinal);
        if (!IsDefault(first) || IsDefault(second)) throw new InvalidOperationException("The default is not the first account.");
        ChooseByKeyboard(window, second, "AgentMenuMakeDefault");
        Wait(window, () => Rows(page)[0] == second && IsDefault(second) && !IsDefault(first) &&
            Part<Button>(second, "AgentMore_").IsFocused, "Make default did not move the account and keep the focus.");
        if (Saved()[0] != second.Row.Profile.Name) throw new InvalidOperationException("The default is not saved.");
        ChooseByKeyboard(window, second, "AgentMenuMoveDown");
        Wait(window, () => Rows(page)[0] == first && IsDefault(first), "Move down did not move the account.");
        ChooseByKeyboard(window, second, "AgentMenuMoveUp");
        Wait(window, () => Rows(page)[0] == second, "Move up did not move the account.");
        ChooseByKeyboard(window, first, "AgentMenuMakeDefault");
        Wait(window, () => Rows(page)[0] == first && Saved().SequenceEqual(before), "The order was not restored.");

        // Another window moves the account back behind this page, which still shows it second.
        var store = new AgentProfileStore(AgentProfileLocation.Resolve());
        var third = store.Attach("Third", second.Row.Profile.AdapterId,
            Directory.CreateDirectory(Path.Combine(first.Row.Folder, "third")).FullName);
        store.Move(second.Row.Profile, int.MaxValue);
        Choose(window, second, "AgentMenuMakeDefault");
        Wait(window, () => Rows(page).Length == 4 && Saved()[0] == second.Row.Profile.Name && Rows(page)[0] == second,
            "Make default must make the account the first, whatever order the page showed: " + string.Join(", ", Saved()));
        store.Remove(third);
        ChooseByKeyboard(window, first, "AgentMenuMakeDefault");
        Wait(window, () => Rows(page).Length == 3 && Rows(page)[0] == first && Saved().SequenceEqual(before),
            "The order was not restored.");
    }

    // Leaves the page as it was: the found account is added by keyboard and detached again.
    private static void CheckDiscovery(TerminalWindow window, AgentAccountsView page)
    {
        var before = Rows(page).Length;
        if (!Texts(page).Any(text => text.StartsWith("Codex · Not found on PATH", StringComparison.Ordinal)) ||
            !Texts(page).Any(text => text.EndsWith("· also used outside AL", StringComparison.Ordinal)))
            throw new InvalidOperationException("The page does not describe what was found.");
        Find<Button>(page, "AgentFoundAdd").Focus(NavigationMethod.Tab);
        Press(window, Key.Enter, PhysicalKey.Enter);
        Wait(window, () => Rows(page).Length == before + 1 && Focused(window)?.Name?.StartsWith("AgentMain_") == true,
            "Adding a found account by keyboard did not add and focus it.");
        var added = Rows(page).Single(row => row.Row.Profile.Name == "Offered");
        if (page.GetVisualDescendants().OfType<Button>().Any(button => button.Name == "AgentFoundAdd"))
            throw new InvalidOperationException("An added account is still offered.");
        new AgentProfileStore(AgentProfileLocation.Resolve()).Remove(added.Row.Profile);
        Click(window, Find<Button>(page, "AgentReload"));
        Wait(window, () => Rows(page).Length == before && State(Rows(page)[1]) == "Not signed in" &&
            page.GetVisualDescendants().OfType<Button>().Any(button => button.Name == "AgentFoundAdd"),
            "A detached account is not offered again.");

        Click(window, Find<Button>(page, "AgentNew"));
        var folder = Find<TextBox>(page, "AgentFormFolder");
        var agent = Find<ComboBox>(page, "AgentFormAgent");
        if (!folder.Text!.EndsWith(@".al\accounts\claude", StringComparison.Ordinal))
            throw new InvalidOperationException("No parent folder is suggested: " + folder.Text);
        agent.SelectedIndex = 1;
        if (!folder.Text.EndsWith(@".al\accounts\codex", StringComparison.Ordinal))
            throw new InvalidOperationException("The suggestion does not follow the agent: " + folder.Text);
        folder.Text = @"D:\Mine";
        agent.SelectedIndex = 0;
        if (folder.Text != @"D:\Mine") throw new InvalidOperationException("A typed folder was replaced.");
        Click(window, Find<Button>(page, "AgentFormCancel"));
        Click(window, Find<Button>(page, "AgentAttach"));
        if (!string.IsNullOrEmpty(folder.Text)) throw new InvalidOperationException("Attach must not suggest a folder.");
        Click(window, Find<Button>(page, "AgentFormCancel"));
    }

    // The page keeps the search it was opened with, so the search asks this field for other accounts.
    private static Func<IReadOnlyList<AgentProfile>, AgentDiscovery>? firstUse;

    // Someone who opens the page for the first time sees the existing accounts without scrolling.
    private static void CheckFirstUse(TerminalWindow window, AgentAccountsView page, string root)
    {
        FoundAgentAccount[] accounts = [.. from adapter in AgentCatalog.BuiltIn.Adapters
            from name in new[] { "Default", "Personal", "Work" }
            select new FoundAgentAccount(adapter.Id, Directory.CreateDirectory(Path.Combine(root, "first", adapter.Id + "-" + name)).FullName,
                name, name == "Default")];
        firstUse = known => new([.. accounts.Where(account =>
            known.All(profile => ((ConfigDirectoryAccount)profile.Account).Directory != account.Directory))], []);
        window.Width = 1000;
        window.Height = 640;
        Click(window, Find<Button>(page, "AgentReload"));
        Button[] Offers() => [.. page.GetVisualDescendants().OfType<Button>().Where(button => button.Name == "AgentFoundAdd")];
        Wait(window, () => Rows(page).Length == 0 && Offers().Length == accounts.Length, "First use does not offer the accounts.");
        var scroll = window.GetVisualDescendants().OfType<ScrollViewer>().Single(view => view.Name == "SettingsScroll");
        scroll.Offset = default;
        Flush(window);
        foreach (var theme in new[] { TerminalTheme.All.Single(item => item.Name == "Paper"), TerminalTheme.Carbon })
        {
            VisualConsistencyChecks.SetTheme(window, theme);
            Flush(window);
            VisualConsistencyChecks.Capture(window, theme, 1, "agents-first-use");
        }
        if (Offers().Any(button => button.TranslatePoint(new(0, button.Bounds.Height), scroll)!.Value.Y > scroll.Viewport.Height))
            throw new InvalidOperationException("Found accounts need scrolling on first use.");
        if (Find<TextBox>(page, "AgentFormName").IsEffectivelyVisible)
            throw new InvalidOperationException("The form must stay closed until it is asked for.");

        // One folder disappears before Add all: the earlier accounts stay and the reason is shown.
        Directory.Delete(accounts[4].Directory);
        var all = Find<Button>(page, "AgentFoundAddAll");
        all.Focus(NavigationMethod.Tab);
        Press(window, Key.Enter, PhysicalKey.Enter);
        var error = Find<TextBlock>(page, "AgentFoundError");
        Wait(window, () => error.IsEffectivelyVisible, "A failed Add all showed no reason.");
        if (Rows(page).Length != 4 || Offers().Length != 2) throw new InvalidOperationException("Add all lost accounts or offers.");
        Directory.CreateDirectory(accounts[4].Directory);
        Click(window, all);
        Wait(window, () => Rows(page).Length == accounts.Length && Offers().Length == 0 && !error.IsVisible && !all.IsVisible &&
            Focused(window)?.Name?.StartsWith("AgentMain_") == true, "Add all did not add the rest and focus it.");
        VisualConsistencyChecks.Capture(window, TerminalTheme.Carbon, 1, "agents-all-added");
    }

    private static void CheckStates(TerminalWindow window, AgentAccountsView page, string root, string tool,
        Action<Window, double> setScaling)
    {
        approvalTools = Path.GetDirectoryName(tool);
        var approvals = DesktopDataFolder.Resolve("Approvals", "AL-approval-tests", "", out var isolated);
        if (!isolated) throw new InvalidOperationException("The approval check requires an isolated approvals folder.");
        try
        {
            firstUse = _ => AgentDiscovery.Nothing;
            var store = new AgentProfileStore(AgentProfileLocation.Resolve());
            string Folder(string name) => Directory.CreateDirectory(Path.Combine(root, "states", name)).FullName;
            store.Attach("Work", "claude", Folder("signed-in"));
            store.Attach("Personal", "claude", Folder("signed-out"));
            store.Attach("Slow", "claude", Folder("late"));
            store.Attach("Busy", "claude", Folder("held"));
            store.Attach("Review", "codex", Folder("review"));
            store.Attach("Second review", "codex", Folder("second-review"));
            store.Attach("Gone", "codex", Folder("removed"));
            Directory.Delete(Path.Combine(root, "states", "removed"));
            window.Width = 900;
            window.Height = 900;
            Click(window, Find<Button>(page, "AgentReload"));
            const string Needs = "Needs approval of the program";
            string[] expected = ["Signed in", "Not signed in", "Not checked yet", "Checking…", Needs, Needs, "Folder missing"];
            Wait(window, () => Rows(page).Length == expected.Length && Rows(page).Select(State).SequenceEqual(expected),
                "The rows do not show one state each: " + string.Join(", ", Rows(page).Select(State)));
            var mains = Rows(page).Select(MainCaption).ToArray();
            if (!mains.SequenceEqual(["Start", "Sign in", "Start", "Start", "Approve and check", "Approve and check", null]))
                throw new InvalidOperationException("The main buttons are wrong: " + string.Join(", ", mains));
            var explanation = Find<TextBlock>(page, "AgentApprovalExplanation");
            if (!explanation.IsVisible || explanation.Text != "AL runs an agent program only after you approve that exact file. " +
                    "You approve it once. AL asks again when the file changes.")
                throw new InvalidOperationException("The approval is not explained: " + explanation.Text);
            var all = Texts(page).Concat(page.GetVisualDescendants().OfType<Control>()
                .Select(control => AutomationProperties.GetName(control) ?? "")).ToArray();
            if (all.Any(text => text.Contains("Detach", StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("The page still says Detach.");
            ExpectNames(page);
            foreach (var theme in new[] { TerminalTheme.Carbon, TerminalTheme.All.Single(item => item.Name == "Paper") })
            {
                VisualConsistencyChecks.SetTheme(window, theme);
                foreach (var (width, scale) in new[] { (900, 1.0), (740, 1.5) })
                {
                    window.Width = width;
                    setScaling(window, scale);
                    Flush(window);
                    ExpectInBounds(window, page, scale);
                    Find<Control>(page, "AgentAccountList").BringIntoView();
                    Flush(window);
                    VisualConsistencyChecks.Capture(window, theme, scale, $"agents-states-{width}");
                }
                setScaling(window, 1.0);
                window.Width = 900;
            }
            VisualConsistencyChecks.SetTheme(window, TerminalTheme.Carbon);
            Flush(window);

            var review = Rows(page)[4];
            if (fixtureRuns != 0) throw new InvalidOperationException("A check ran a program without an approval.");
            using var other = new OtherWindow(review.Row.Profile.Id);
            var host = AlDialogHost.For(window);
            Button Open()
            {
                // A change of the account checks it again, and while it is checked the button starts the agent.
                Wait(window, () => State(review) == Needs, "The account does not wait for approval: " + State(review));
                Part<Button>(review, "AgentMain_").Focus(NavigationMethod.Tab);
                Press(window, Key.Enter, PhysicalKey.Enter);
                Wait(window, () => host.IsOpen, "Approve and check did not ask.");
                return host.Surface!.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "ApproveCli");
            }
            var approve = Open();
            var shown = Texts(host.Surface!);
            var buttons = host.Surface!.GetVisualDescendants().OfType<Button>()
                .Select(button => WorkspaceButtonStyle.GetCaption(button.Content)).ToArray();
            if (!shown.Contains("Approve Codex program") || !shown.Contains("SHA-256 fingerprint") ||
                !shown.Any(text => text.Contains("bytes · Last modified", StringComparison.Ordinal)) ||
                shown.Contains("Working directory") || !buttons.SequenceEqual(["Cancel", "Approve"]) ||
                !host.Surface!.GetVisualDescendants().OfType<TextBox>().Any(box => box.Text == tool))
                throw new InvalidOperationException("The approval dialog is wrong: " + string.Join(" | ", shown));
            VisualConsistencyChecks.Capture(window, TerminalTheme.Carbon, 1, "agents-approve");
            Press(window, Key.Escape, PhysicalKey.Escape);
            Wait(window, () => !host.IsOpen && !window.StartingAgent, "Escape did not cancel the approval.");
            if (State(review) != Needs) throw new InvalidOperationException("A cancelled approval changed the state.");

            // Without a program the approval asks for it, and its picker does not speak of a launch.
            var path = Environment.GetEnvironmentVariable("PATH");
            noProgram = true;
            try
            {
                Environment.SetEnvironmentVariable("PATH", approvalTools);
                Part<Button>(review, "AgentMain_").Focus(NavigationMethod.Tab);
                Press(window, Key.Enter, PhysicalKey.Enter);
                Wait(window, () => host.Title == "Locate Codex?", "A missing program was not asked for.");
                var choose = host.Surface!.GetVisualDescendants().OfType<Button>().Single(button => !button.IsCancel);
                choose.Focus(NavigationMethod.Tab);
                Press(window, Key.Enter, PhysicalKey.Enter);
                Wait(window, () => host.Title == "Discover command-line tools", "No picker opened.");
                var pick = Find<Button>(host.Surface!, "ReviewCliLaunch");
                if (WorkspaceButtonStyle.GetCaption(pick.Content) != "Review program")
                    throw new InvalidOperationException("The picker says: " + WorkspaceButtonStyle.GetCaption(pick.Content));
                Wait(window, () => pick.IsEffectivelyEnabled, "The scan did not end.");
                host.Cancel();
                Wait(window, () => !host.IsOpen && !window.StartingAgent, "The picker did not close.");
            }
            finally
            {
                noProgram = false;
                Environment.SetEnvironmentVariable("PATH", path);
            }

            // The second window shows the accounts in an order that this one changes now.
            other.ExpectState(Needs);
            other.ExpectRenameRefused();
            var moved = Rows(page)[5];
            Choose(window, moved, "AgentMenuMakeDefault");
            other.ExpectDefault(moved.Row.Profile.Id);
            Choose(window, review, "AgentMenuMakeDefault");
            other.ExpectDefault(review.Row.Profile.Id);
            Wait(window, () => Rows(page)[4] == review, "The order was not restored.");
            other.ExpectFocusKept(moved.Row.Profile.Id);
            other.ExpectFocusKept(review.Row.Profile.Id);
            Wait(window, () => Rows(page)[4] == review, "The order was not restored.");
            if (fixtureRuns != 0) throw new InvalidOperationException("Following another window checked a program.");

            approve = Open();
            approve.Focus(NavigationMethod.Tab);
            Press(window, Key.Enter, PhysicalKey.Enter);
            Wait(window, () => State(review) == "Signed in" && State(Rows(page)[5]) == "Signed in" && !explanation.IsVisible,
                "The approval did not check every account of the agent.");
            other.ExpectState("Signed in");
            if (window.StartingAgent || window.Controller.Current is not null)
                throw new InvalidOperationException("Approving must start no terminal.");

            // Every check that began before the change has to end first: it reads the program, and a status command
            // of the unchanged program may still be due. One check of each page is left unanswered until now.
            answerBusy.SetResult();
            Wait(window, () => page.ChecksIdle && other.ChecksIdle, "The checks of the two pages did not end.");
            var runs = fixtureRuns;
            File.AppendAllText(tool, "changed");
            Click(window, Find<Button>(page, "AgentReload"));
            Wait(window, () => State(Rows(page)[4]) == Needs && State(Rows(page)[5]) == Needs,
                "A changed program must be approved again.");
            review = Rows(page)[4];
            if (Part<TextBlock>(review, "AgentSignInReason_").Text != "The program changed since you approved it.")
                throw new InvalidOperationException("A changed program is not named.");
            if (fixtureRuns != runs) throw new InvalidOperationException("A changed program ran.");
            Open();
            if (!Texts(host.Surface!).Any(text => text.StartsWith("This file changed since you approved it.", StringComparison.Ordinal)))
                throw new InvalidOperationException("The change notice is missing.");
            host.Cancel();
            Wait(window, () => !host.IsOpen && !window.StartingAgent, "The dialog did not close.");
        }
        finally
        {
            approvalTools = null;
            if (Directory.Exists(approvals)) Directory.Delete(approvals, recursive: true);
        }
    }

    /// <summary>A second window with the accounts page over the same file, watching one Codex account.</summary>
    private sealed class OtherWindow : IDisposable
    {
        private readonly TerminalWindow window = new(true) { Width = 900, Height = 900 };
        private readonly AgentAccountsView page;
        private readonly Guid watched;

        internal OtherWindow(Guid watched)
        {
            this.watched = watched;
            window.Show();
            Flush(window);
            var open = (Task)typeof(TerminalWindow).GetMethod("OpenSettingsAsync",
                BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, null)!;
            open.GetAwaiter().GetResult();
            Flush(window);
            var settings = window.GetVisualDescendants().OfType<SettingsView>().Single();
            settings.NavigateTo(new("agents"));
            page = settings.AgentAccounts;
            Wait(window, () => Rows(page).Length == 7, "The second window did not list the accounts.");
        }

        internal bool ChecksIdle
        {
            get
            {
                Flush(window);
                return page.ChecksIdle;
            }
        }

        private AgentAccountRowView Row => Rows(page).Single(row => row.Row.Profile.Id == watched);

        internal void ExpectState(string state) =>
            Wait(window, () => State(Row) == state, $"The second window does not show {state}: {State(Row)}");

        // Follows without a reload.
        internal void ExpectDefault(Guid id) => Wait(window,
            () => Rows(page).First(row => row.Row.AgentName == "Codex").Row.Profile.Id == id &&
                Part<TextBlock>(Rows(page).Single(row => row.Row.Profile.Id == id), "AgentDescription_").Text ==
                    "Codex · Default for Codex", "The second window keeps the old order.");

        // The focused row changes its place under the keyboard.
        internal void ExpectFocusKept(Guid moved)
        {
            var more = Part<Button>(Rows(page).Single(row => row.Row.Profile.Id == moved), "AgentMore_");
            more.Focus(NavigationMethod.Tab);
            var store = new AgentProfileStore(AgentProfileLocation.Resolve());
            store.Move(store.Find(moved)!, int.MinValue);
            _ = AgentAccounts.Shared.ReloadAsync();
            ExpectDefault(moved);
            Flush(window);
            if (!more.IsFocused) throw new InvalidOperationException("The second window lost the focus.");
        }

        // A name typed here must not overwrite one that another window saved while the editor was open.
        internal void ExpectRenameRefused()
        {
            var row = Row;
            var original = row.Row.Profile.Name;
            Choose(window, row, "AgentMenuRename");
            var editor = Part<TextBox>(row, "AgentRenameInput_");
            Wait(window, () => editor.IsVisible, "The name editor did not open.");
            var store = new AgentProfileStore(AgentProfileLocation.Resolve());
            store.Rename(store.Find(watched)!, "Named elsewhere");
            _ = AgentAccounts.Shared.ReloadAsync();
            Wait(window, () => row.Row.Profile.Name == "Named elsewhere", "The row did not follow the new name.");
            editor.Text = "Named here";
            Click(window, Part<Button>(row, "AgentRenameSave_"));
            var error = Part<TextBlock>(row, "AgentRowError_");
            Wait(window, () => error.IsVisible, "Save overwrote the name of the other window without a word.");
            if (!error.Text!.Contains("changed in another window", StringComparison.Ordinal) ||
                store.Find(watched)!.Name != "Named elsewhere")
                throw new InvalidOperationException("The other name was not kept: " + store.Find(watched)!.Name);
            Click(window, Part<Button>(row, "AgentRenameCancel_"));
            store.Rename(store.Find(watched)!, original);
            _ = AgentAccounts.Shared.ReloadAsync();
            Wait(window, () => row.Row.Profile.Name == original, "The name was not restored.");
        }

        public void Dispose()
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    private static T Part<T>(AgentAccountRowView row, string prefix) where T : Control =>
        Find<T>(row, prefix + row.Row.Profile.Id.ToString("N"));

    /// <summary>The caption of the main button, or null when the row has none.</summary>
    private static string? MainCaption(AgentAccountRowView row) => Part<Button>(row, "AgentMain_") is { IsVisible: true } button
        ? WorkspaceButtonStyle.GetCaption(button.Content) : null;

    private static MenuFlyout Menu(AgentAccountRowView row) =>
        (MenuFlyout)FlyoutBase.GetAttachedFlyout(Part<Button>(row, "AgentMore_"))!;

    private static MenuItem[] Items(AgentAccountRowView row) => [.. Menu(row).Items.OfType<MenuItem>()];

    private static void ChooseByKeyboard(Window window, AgentAccountRowView row, string name)
    {
        Part<Button>(row, "AgentMore_").Focus(NavigationMethod.Tab);
        Press(window, Key.Enter, PhysicalKey.Enter);
        var item = Items(row).Single(entry => entry.Name == name);
        // Keys that arrive before the menu is shown are lost.
        Wait(window, () => Menu(row).IsOpen && item.IsEffectivelyVisible, "The menu did not open for " + name);
        for (var step = 0; step < 12 && !item.IsFocused; step++) Press(window, Key.Down, PhysicalKey.ArrowDown);
        if (!item.IsFocused)
            throw new InvalidOperationException($"The keyboard did not reach {name}: menu open {Menu(row).IsOpen}, " +
                $"enabled {item.IsEffectivelyEnabled}, focus on {Focused(window)?.GetType().Name} {Focused(window)?.Name}");
        Press(window, Key.Enter, PhysicalKey.Enter);
    }

    private static void Choose(Window window, AgentAccountRowView row, string name)
    {
        Click(window, Part<Button>(row, "AgentMore_"));
        var item = Items(row).Single(entry => entry.Name == name);
        item.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
        Menu(row).Hide();
        Flush(window);
    }

    private static string State(AgentAccountRowView row) =>
        Find<TextBlock>(row, "AgentSignInState_" + row.Row.Profile.Id.ToString("N")).Text ?? "";

    private static AgentAccountsView OpenPage(TerminalWindow window)
    {
        Flush(window);
        var open = (Task)typeof(TerminalWindow).GetMethod("OpenSettingsAsync",
            BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, null)!;
        open.GetAwaiter().GetResult();
        Flush(window);
        var settings = window.GetVisualDescendants().OfType<SettingsView>().Single();
        settings.NavigateTo(new("agents"));
        var page = settings.AgentAccounts;
        Wait(window, () => Rows(page).Length == 2 && Find<Button>(page, "AgentAttach").IsEffectivelyEnabled, "Accounts did not load.");
        return page;
    }

    private static void CheckLayout(Window window, AgentAccountsView page, Action<Window, double> setScaling)
    {
        var longRow = Rows(page)[0];
        var missing = Rows(page)[1];
        if (!Texts(missing).Any(text => text.Contains("Folder missing", StringComparison.Ordinal)))
            throw new InvalidOperationException("The missing folder is not stated.");
        foreach (var scale in new[] { 1.0, 1.5, 2.0 })
        {
            setScaling(window, scale);
            foreach (var width in new[] { 1100, 740 })
            {
                window.Width = width;
                Flush(window);
                ExpectInBounds(window, page, scale);
                Click(window, Find<Button>(page, "AgentNew"));
                Find<TextBox>(page, "AgentFormName").Text = "Long " + new string('n', 50);
                Find<TextBox>(page, "AgentFormFolder").Text = longRow.Row.Folder;
                Flush(window);
                if (!Find<TextBlock>(page, "AgentFormPreview").Text!.EndsWith(
                    Path.Combine(longRow.Row.Folder, "Long " + new string('n', 50)), StringComparison.Ordinal))
                    throw new InvalidOperationException("The full folder path is not previewed.");
                ExpectInBounds(window, page, scale);
                Click(window, Find<Button>(page, "AgentFormCancel"));
                Choose(window, longRow, "AgentMenuRename");
                ExpectInBounds(window, page, scale);
                Press(window, Key.Escape, PhysicalKey.Escape);
                if (longRow.IsRenaming || !page.IsEffectivelyVisible)
                    throw new InvalidOperationException("Escape must close the name editor and stay on the page.");
            }
        }
        setScaling(window, 1.0);
        window.Width = 900;
        Flush(window);
    }

    private static void CheckKeyboard(TerminalWindow window, AgentAccountsView page, string root)
    {
        var folder = Directory.CreateDirectory(Path.Combine(root, "typed")).FullName;
        var attach = Find<Button>(page, "AgentAttach");
        attach.Focus(NavigationMethod.Tab);
        Press(window, Key.Enter, PhysicalKey.Enter);
        var name = Find<TextBox>(page, "AgentFormName");
        if (!name.IsFocused) throw new InvalidOperationException("The form did not focus the name.");
        Press(window, Key.Escape, PhysicalKey.Escape);
        if (name.IsEffectivelyVisible || !attach.IsFocused || !page.IsEffectivelyVisible)
            throw new InvalidOperationException("Escape must close the form and return the focus.");

        Press(window, Key.Enter, PhysicalKey.Enter);
        Type(window, "Typed");
        Press(window, Key.Tab, PhysicalKey.Tab);
        if (!Find<ComboBox>(page, "AgentFormAgent").IsKeyboardFocusWithin)
            throw new InvalidOperationException("Tab did not reach the agent choice.");
        Press(window, Key.Tab, PhysicalKey.Tab);
        var input = Find<TextBox>(page, "AgentFormFolder");
        if (!input.IsFocused) throw new InvalidOperationException("Tab did not reach the folder.");
        Type(window, folder + "-absent");
        Press(window, Key.Enter, PhysicalKey.Enter);
        var error = Find<TextBlock>(page, "AgentFormError");
        Wait(window, () => error.IsEffectivelyVisible, "A failed attach showed no reason.");
        if (name.Text != "Typed" || input.Text != folder + "-absent" || Rows(page).Length != 2)
            throw new InvalidOperationException("A failed attach lost the input.");
        input.Focus();
        input.Text = folder;
        Press(window, Key.Enter, PhysicalKey.Enter);
        Wait(window, () => Rows(page).Length == 3 && Focused(window)?.Name?.StartsWith("AgentMain_") == true,
            "Attach by keyboard did not add the account and focus it.");
        var added = Rows(page)[2];
        var id = added.Row.Profile.Id.ToString("N");
        ExpectNames(page);

        ChooseByKeyboard(window, added, "AgentMenuRename");
        var editor = Find<TextBox>(added, "AgentRenameInput_" + id);
        Wait(window, () => editor.IsFocused, "Rename did not focus the name.");
        ExpectNames(page);
        Type(window, "Renamed");
        Press(window, Key.Enter, PhysicalKey.Enter);
        Wait(window, () => added.Row.Profile.Name == "Renamed" && !added.IsRenaming &&
            Focused(window)?.Name == "AgentMain_" + id, "Rename by keyboard failed or lost the focus.");

        var middle = Rows(page)[1];
        var more = Part<Button>(middle, "AgentMore_");
        if (Part<Button>(middle, "AgentMain_").IsVisible)
            throw new InvalidOperationException("A missing folder has no main button.");
        var host = AlDialogHost.For(window);
        ChooseByKeyboard(window, middle, "AgentMenuRemove");
        Wait(window, () => host.IsOpen, "Removing did not ask.");
        var asked = Texts(host.Surface!);
        if (!asked.Contains("Remove account?") ||
            !asked.Contains($"AL forgets Missing. The folder {middle.Row.Folder} and its sign-in stay on disk.") ||
            asked.Any(text => text.Contains("Detach", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException("The confirmation is wrong: " + string.Join(" | ", asked));
        Press(window, Key.Escape, PhysicalKey.Escape);
        if (host.IsOpen || Rows(page).Length != 3 || !more.IsFocused)
            throw new InvalidOperationException("Cancelling the confirmation must keep the account.");
        ChooseByKeyboard(window, middle, "AgentMenuRemove");
        Wait(window, () => host.IsOpen, "Removing did not ask.");
        var accept = host.Surface!.GetVisualDescendants().OfType<Button>().Single(button => !button.IsCancel);
        if (WorkspaceButtonStyle.GetCaption(accept.Content) != "Remove account")
            throw new InvalidOperationException("The confirm button does not say Remove account.");
        accept.Focus(NavigationMethod.Tab);
        Press(window, Key.Enter, PhysicalKey.Enter);
        Wait(window, () => Rows(page).Length == 2 && Focused(window)?.Name == "AgentMain_" + id,
            "Removing must move the focus to the next account.");

        var settings = window.GetVisualDescendants().OfType<SettingsView>().Single();
        settings.NavigateTo(new("themes"));
        Flush(window);
        var search = Find<TextBox>(settings, "SettingsSearchQuery");
        search.Text = "claude";
        search.Focus();
        Press(window, Key.Enter, PhysicalKey.Enter);
        Wait(window, () => Focused(window)?.Name == "AgentFoundAdd", "Settings search did not reach the accounts page.");

        var chosen = Directory.CreateDirectory(Path.Combine(root, "picked")).FullName;
        var real = page.Dialogs;
        page.Dialogs = real with { PickFolder = _ => Task.FromResult<string?>(chosen) };
        Click(window, Find<Button>(page, "AgentNew"));
        Click(window, Find<Button>(page, "AgentFormBrowse"));
        Find<TextBox>(page, "AgentFormName").Text = "Fresh";
        ExpectNames(page);
        Click(window, Find<Button>(page, "AgentFormSubmit"));
        Wait(window, () => Rows(page).Length == 3 && Directory.Exists(Path.Combine(chosen, "Fresh")),
            "The new account folder was not created in the picked folder.");
        page.Dialogs = real;
    }

    private static void CheckUnusableFile(Window window, string file)
    {
        var page = window.GetVisualDescendants().OfType<AgentAccountsView>().Single();
        var valid = File.ReadAllText(file);
        File.WriteAllText(file, "{");
        var problem = Find<TextBlock>(page, "AgentAccountProblem");
        Click(window, Find<Button>(page, "AgentReload"));
        Wait(window, () => problem.IsEffectivelyVisible, "A damaged file showed no reason.");
        if (Find<Button>(page, "AgentAttach").IsEffectivelyEnabled || Find<Button>(page, "AgentNew").IsEffectivelyEnabled ||
            !Find<Button>(page, "AgentReload").IsEffectivelyEnabled || Rows(page).Length != 0)
            throw new InvalidOperationException("A damaged file must disable the actions and offer a reload.");
        File.WriteAllText(file, valid);
        Click(window, Find<Button>(page, "AgentReload"));
        Wait(window, () => Rows(page).Length == 3 && !problem.IsVisible, "Reload after repair failed.");
    }

    // Images are written only when AL_PALETTE_EVIDENCE names a folder.
    private static void Capture(TerminalWindow window, AgentAccountsView page, Action<Window, double> setScaling)
    {
        foreach (var theme in new[] { TerminalTheme.Carbon, TerminalTheme.All.Single(item => item.Name == "Paper") })
        {
            VisualConsistencyChecks.SetTheme(window, theme);
            Flush(window);
            var warning = Rows(page)[0].GetVisualDescendants().OfType<TextBlock>()
                .Single(block => block.Name?.StartsWith("AgentSignInWarning_") == true);
            if (((Avalonia.Media.ISolidColorBrush)warning.Foreground!).Color != new ThemeColors(theme).Warning)
                throw new InvalidOperationException("The warning does not follow the theme: " + theme.Name);
            foreach (var (width, height, scale) in new[] { (1000, 640, 1.0), (740, 640, 1.5) })
            {
                setScaling(window, scale);
                window.Width = width;
                window.Height = height;
                Flush(window);
                VisualConsistencyChecks.Capture(window, theme, scale, $"agents-{width}");
                Click(window, Find<Button>(page, "AgentNew"));
                Find<TextBox>(page, "AgentFormName").Text = "Personal";
                Find<TextBox>(page, "AgentFormFolder").Text = @"D:\Accounts";
                Flush(window);
                Find<Control>(page, "AgentAccountForm").BringIntoView();
                Flush(window);
                VisualConsistencyChecks.Capture(window, theme, scale, $"agents-form-{width}");
                Find<Control>(page, "AgentFoundAccounts").BringIntoView();
                Flush(window);
                VisualConsistencyChecks.Capture(window, theme, scale, $"agents-found-{width}");
                Click(window, Find<Button>(page, "AgentFormCancel"));
            }
            Choose(window, Rows(page)[0], "AgentMenuRemove");
            Wait(window, () => AlDialogHost.For(window).IsOpen, "Removing did not ask.");
            VisualConsistencyChecks.Capture(window, theme, window.RenderScaling, "agents-remove");
            AlDialogHost.For(window).Cancel();
            Flush(window);
        }
        setScaling(window, 1.0);
    }

    private static void ExpectInBounds(Window window, AgentAccountsView page, double scale)
    {
        var scroll = window.GetVisualDescendants().OfType<ScrollViewer>().Single(view => view.Name == "SettingsScroll");
        foreach (var control in page.GetVisualDescendants().OfType<Control>().Where(control =>
            control is Button or TextBox or ComboBox or TextBlock && control.IsEffectivelyVisible))
        {
            var position = control.TranslatePoint(default, scroll)!.Value;
            if (control.Bounds.Width <= 0 || control.Bounds.Height <= 0 || position.X < -1 ||
                position.X + control.Bounds.Width > scroll.Viewport.Width + 1)
                throw new InvalidOperationException(
                    $"Clipped {control.Name ?? control.GetType().Name} at {scale}, width {window.Width}: {position} {control.Bounds}");
        }
    }

    private static void ExpectNames(AgentAccountsView page)
    {
        foreach (var control in page.GetVisualDescendants().OfType<Control>().Where(control =>
            control is Button or TextBox or ComboBox && control.IsEffectivelyVisible && control.TemplatedParent is null))
            if (string.IsNullOrWhiteSpace(AutomationProperties.GetName(control)))
                throw new InvalidOperationException("No accessible name: " + control.Name);
    }

    private static AgentAccountRowView[] Rows(AgentAccountsView page) =>
        page.GetVisualDescendants().OfType<AgentAccountRowView>().ToArray();

    private static string[] Texts(Visual root) =>
        root.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text ?? "").ToArray();

    private static T Find<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);

    private static Control? Focused(Window window) => window.FocusManager?.GetFocusedElement() as Control;

    private static void Click(Window window, Button button)
    {
        button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Flush(window);
    }

    private static void Press(Window window, Key key, PhysicalKey physical)
    {
        window.KeyPress(key, RawInputModifiers.None, physical, "");
        window.KeyRelease(key, RawInputModifiers.None, physical, "");
        Flush(window);
    }

    private static void Type(Window window, string text)
    {
        window.KeyTextInput(text);
        Flush(window);
    }

    private static void Flush(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }

    private static void Wait(Window window, Func<bool> condition, string failure)
    {
        var timer = Stopwatch.StartNew();
        while (true)
        {
            Flush(window);
            if (condition()) return;
            if (timer.Elapsed > TimeSpan.FromSeconds(10)) throw new InvalidOperationException(failure);
            Thread.Sleep(5);
        }
    }
}
