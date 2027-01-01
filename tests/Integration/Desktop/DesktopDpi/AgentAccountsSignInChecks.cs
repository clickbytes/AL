using AL.Desktop;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using static AgentAccountsPageDriver;

/// <summary>What a row says about the sign-in of its account and what its actions do.</summary>
internal static class AgentAccountsSignInChecks
{
    // The rows are: signed in with overridden settings, signed out, and a check that timed out.
    internal static void CheckSignIn(TerminalWindow window, AgentAccountsView page)
    {
        var signedIn = Rows(page)[0];
        var signedOut = Rows(page)[1];
        var late = Rows(page)[2];
        Wait(window, () => State(signedIn) == "Signed in" && State(signedOut) == "Not signed in" &&
            State(late) == "Not checked yet", "The states are not shown.");
        if (Part<TextBlock>(late, "AgentSignInReason_").Text != "The program did not answer in time." ||
            Part<TextBlock>(signedIn, "AgentSignInReason_").IsVisible ||
            !Part<Button>(late, "AgentRetry_").IsVisible || Part<Button>(signedIn, "AgentRetry_").IsVisible)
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
        if (!more.IsFocused) throw new InvalidOperationException("Tab did not reach More." + FocusChanges.Describe(window));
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
}
