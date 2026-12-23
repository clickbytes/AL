using System.Diagnostics;
using System.Reflection;
using AL.Agents;
using AL.Desktop;
using AL.Discovery;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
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
        var offered = Directory.CreateDirectory(Path.Combine(root.FullName, "offered-folder-with-a-long-name-0123456789-abcdefghij")).FullName;
        AgentDiscovery.Search = (_, known) => firstUse?.Invoke(known) ?? new(
            known.Any(profile => ((ConfigDirectoryAccount)profile.Account).Directory == offered) ? []
                : [new("codex", offered, "Offered", true)],
            [new("claude", "Claude Code", Path.Combine(offered, "claude.exe")), new("codex", "Codex", null)]);
        var window = new TerminalWindow(true) { Width = 900, Height = 580 };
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
            foreach (var profile in store.List()) store.Detach(profile);
            CheckFirstUse(window, page, root.FullName);
            foreach (var profile in store.List()) store.Detach(profile);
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

    // No CLI runs: the folder name decides the answer.
    private static void StandIn()
    {
        var approval = new CliApproval(new CliCandidate("claude", "Claude Code", @"C:\al-tests-absent\claude.exe",
            CliSource.Manual, null, null, CliFileKind.NativeExecutable), new CliFileIdentity(1, DateTime.UnixEpoch, "00"));
        AgentStatusSources.FindRemembered = (_, _) => Task.FromResult<CliApproval?>(approval);
        AgentStatusSources.CheckStatus = (_, account, _, cancellation) =>
        {
            if (held is { } pending)
            {
                lock (pending) pending.Add(cancellation);
                var unanswered = new TaskCompletionSource<AgentStatusResult?>();
                cancellation.Register(() => unanswered.TrySetCanceled(cancellation));
                return unanswered.Task;
            }
            return Task.FromResult<AgentStatusResult?>(Path.GetFileName(((ConfigDirectoryAccount)account).Directory) switch
            {
                "typed" => new(AgentSignInState.SignedOut),
                "Fresh" => new(AgentSignInState.Unknown, AgentStatusFailure.TimedOut),
                _ => new(AgentSignInState.SignedIn)
            });
        };
    }

    private static void CheckHiddenPage(TerminalWindow window, AgentAccountsView page)
    {
        var settings = window.GetVisualDescendants().OfType<SettingsView>().Single();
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
        Wait(window, () => State(Rows(page)[0]) == "Signed in" && State(Rows(page)[1]) == "Signed out",
            "Showing the page again did not check.");
    }

    // The rows are: signed in with overridden settings, signed out, and a check that timed out.
    private static void CheckSignIn(TerminalWindow window, AgentAccountsView page)
    {
        var signedIn = Rows(page)[0];
        var signedOut = Rows(page)[1];
        Wait(window, () => State(signedIn) == "Signed in" && State(signedOut) == "Signed out" &&
            State(Rows(page)[2]) == "Sign-in state unknown. The CLI did not answer in time.", "Sign-in states are not shown.");
        var warning = Texts(signedIn).Single(text => text.StartsWith("Settings in this folder", StringComparison.Ordinal));
        if (warning != "Settings in this folder can replace or restrict this login: ANTHROPIC_API_KEY, CLAUDE_CODE_USE_BEDROCK, apiKeyHelper\n" +
                "Settings managed on this computer can replace or restrict this login: forceLoginOrgUUID" ||
            Texts(page).Any(text => text.Contains("never-shown", StringComparison.Ordinal)))
            throw new InvalidOperationException("The override warning is wrong: " + warning);
        if (!AutomationProperties.GetName(signedIn)!.Contains("Signed in", StringComparison.Ordinal))
            throw new InvalidOperationException("The row name does not state the sign-in.");
        ExpectNames(page);
        var captions = Rows(page).Select(row => WorkspaceButtonStyle.GetCaption(
            Find<Button>(row, "AgentSignIn_" + row.Row.Profile.Id.ToString("N")).Content)).ToArray();
        if (!captions.SequenceEqual(["Sign in again", "Sign in", "Sign in"]))
            throw new InvalidOperationException("The sign-in buttons are wrong: " + string.Join(", ", captions));
        if (!Texts(Rows(page)[2]).Contains("?") || Texts(signedIn).Contains("?") || Texts(signedOut).Contains("?"))
            throw new InvalidOperationException("The unknown state has no mark of its own.");

        var started = new List<Guid>();
        var real = page.Dialogs;
        page.Dialogs = real with { SignIn = id => { started.Add(id); return Task.FromResult(true); } };
        var id = signedIn.Row.Profile.Id.ToString("N");
        var signIn = Find<Button>(signedIn, "AgentSignIn_" + id);
        signIn.Focus(NavigationMethod.Tab);
        var host = AlDialogHost.For(window);
        Press(window, Key.Enter, PhysicalKey.Enter);
        var dialog = host.Surface ?? throw new InvalidOperationException("Signing in again did not ask.");
        if (!Texts(dialog).Any(text => text.Contains("replaces the stored login", StringComparison.Ordinal)))
            throw new InvalidOperationException("The question does not say that the login is replaced.");
        Press(window, Key.Escape, PhysicalKey.Escape);
        if (host.IsOpen || started.Count != 0 || !signIn.IsFocused || State(signedIn) != "Signed in")
            throw new InvalidOperationException("Cancelling the question must change nothing.");
        Press(window, Key.Enter, PhysicalKey.Enter);
        var accept = host.Surface!.GetVisualDescendants().OfType<Button>().Single(button => !button.IsCancel);
        accept.Focus(NavigationMethod.Tab);
        Press(window, Key.Enter, PhysicalKey.Enter);
        Wait(window, () => started.SequenceEqual([signedIn.Row.Profile.Id]) &&
            State(signedIn) == "Sign-in state unknown. Check again after signing in.", "Sign in did not start.");
        if (State(signedOut) != "Signed out") throw new InvalidOperationException("Another profile changed.");

        signIn.Focus(NavigationMethod.Tab);
        Press(window, Key.Tab, PhysicalKey.Tab);
        if (!Find<Button>(signedIn, "AgentCheck_" + id).IsFocused)
            throw new InvalidOperationException("Tab did not reach Check.");
        Press(window, Key.Enter, PhysicalKey.Enter);
        Wait(window, () => State(signedIn) == "Signed in", "Check did not run again.");

        Click(window, Find<Button>(signedOut, "AgentSignIn_" + signedOut.Row.Profile.Id.ToString("N")));
        if (host.IsOpen || started.Count != 2)
            throw new InvalidOperationException("A signed-out profile must start without a question.");
        Click(window, Find<Button>(signedOut, "AgentCheck_" + signedOut.Row.Profile.Id.ToString("N")));
        Wait(window, () => State(signedOut) == "Signed out", "Check did not run again.");
        page.Dialogs = real;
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
        Wait(window, () => Rows(page).Length == before + 1 && Focused(window)?.Name?.StartsWith("AgentRename_") == true,
            "Adding a found account by keyboard did not add and focus it.");
        var added = Rows(page).Single(row => row.Row.Profile.Name == "Offered");
        if (page.GetVisualDescendants().OfType<Button>().Any(button => button.Name == "AgentFoundAdd"))
            throw new InvalidOperationException("An added account is still offered.");
        new AgentProfileStore(AgentProfileLocation.Resolve()).Detach(added.Row.Profile);
        Click(window, Find<Button>(page, "AgentReload"));
        Wait(window, () => Rows(page).Length == before && State(Rows(page)[1]) == "Signed out" &&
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
            Focused(window)?.Name?.StartsWith("AgentRename_") == true, "Add all did not add the rest and focus it.");
        VisualConsistencyChecks.Capture(window, TerminalTheme.Carbon, 1, "agents-all-added");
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
                Click(window, Find<Button>(longRow, "AgentRename_" + longRow.Row.Profile.Id.ToString("N")));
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
        Wait(window, () => Rows(page).Length == 3 && Focused(window)?.Name?.StartsWith("AgentRename_") == true,
            "Attach by keyboard did not add the account and focus it.");
        var added = Rows(page)[2];
        var id = added.Row.Profile.Id.ToString("N");
        ExpectNames(page);

        Press(window, Key.Enter, PhysicalKey.Enter);
        var editor = Find<TextBox>(added, "AgentRenameInput_" + id);
        if (!editor.IsFocused) throw new InvalidOperationException("Rename did not focus the name.");
        ExpectNames(page);
        Type(window, "Renamed");
        Press(window, Key.Enter, PhysicalKey.Enter);
        Wait(window, () => added.Row.Profile.Name == "Renamed" && !added.IsRenaming &&
            Focused(window)?.Name == "AgentRename_" + id, "Rename by keyboard failed or lost the focus.");

        var middle = Rows(page)[1];
        var rename = Find<Button>(middle, "AgentRename_" + middle.Row.Profile.Id.ToString("N"));
        rename.Focus(NavigationMethod.Tab);
        Press(window, Key.Tab, PhysicalKey.Tab);
        var detach = Find<Button>(middle, "AgentDetach_" + middle.Row.Profile.Id.ToString("N"));
        if (!detach.IsFocused) throw new InvalidOperationException("Tab did not reach Detach.");
        var host = AlDialogHost.For(window);
        Press(window, Key.Enter, PhysicalKey.Enter);
        var dialog = host.Surface ?? throw new InvalidOperationException("Detach did not ask.");
        if (!Texts(dialog).Any(text => text.Contains("stay on disk", StringComparison.Ordinal)))
            throw new InvalidOperationException("The confirmation does not say that the folder stays.");
        Press(window, Key.Escape, PhysicalKey.Escape);
        if (host.IsOpen || Rows(page).Length != 3 || !detach.IsFocused)
            throw new InvalidOperationException("Cancelling the confirmation must keep the account.");
        Press(window, Key.Enter, PhysicalKey.Enter);
        var accept = host.Surface!.GetVisualDescendants().OfType<Button>().Single(button => !button.IsCancel);
        accept.Focus(NavigationMethod.Tab);
        Press(window, Key.Enter, PhysicalKey.Enter);
        Wait(window, () => Rows(page).Length == 2 && Focused(window)?.Name == "AgentRename_" + id,
            "Detach must move the focus to the next account.");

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
            var row = Rows(page)[0];
            Click(window, Find<Button>(row, "AgentDetach_" + row.Row.Profile.Id.ToString("N")));
            VisualConsistencyChecks.Capture(window, theme, window.RenderScaling, "agents-detach");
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
