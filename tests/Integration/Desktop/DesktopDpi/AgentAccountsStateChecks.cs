using AL.Agents;
using AL.Desktop;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using static AgentAccountsPageDriver;

/// <summary>One state for each account and the approval of the program, followed by a second window.</summary>
internal static class AgentAccountsStateChecks
{
    internal static void CheckStates(TerminalWindow window, AgentAccountsView page, string root, string tool,
        Action<Window, double> setScaling)
    {
        AgentStandIns.ApprovalTools = Path.GetDirectoryName(tool);
        var approvals = DesktopDataFolder.Resolve("Approvals", "AL-approval-tests", "", out var isolated);
        if (!isolated) throw new InvalidOperationException("The approval check requires an isolated approvals folder.");
        try
        {
            FirstUse = _ => AgentDiscovery.Nothing;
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
            if (AgentStandIns.FixtureRuns != 0) throw new InvalidOperationException("A check ran a program without an approval.");
            using var other = new AgentAccountsOtherWindow(review.Row.Profile.Id);
            var host = AlDialogHost.For(window);
            Notice? Refusal() => window.Notices.History.FirstOrDefault();
            Button Open()
            {
                for (var attempt = 1; ; attempt++)
                {
                    // A change of the accounts checks them again, and while one is checked its button starts the agent.
                    // This window has no host and refuses that with a notice. Then the key is pressed again.
                    Wait(window, () => State(review) == Needs, "The account does not wait for approval: " + State(review));
                    var before = Refusal();
                    Part<Button>(review, "AgentMain_").Focus(NavigationMethod.Tab);
                    Press(window, Key.Enter, PhysicalKey.Enter);
                    Wait(window, () => host.IsOpen || attempt < 3 && !ReferenceEquals(Refusal(), before),
                        () => $"Approve and check did not ask. The account shows \"{State(review)}\", notice: {Refusal()?.Text}.");
                    if (host.IsOpen)
                        return host.Surface!.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "ApproveCli");
                }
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
            NoProgram = true;
            try
            {
                Environment.SetEnvironmentVariable("PATH", AgentStandIns.ApprovalTools);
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
                NoProgram = false;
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
            if (AgentStandIns.FixtureRuns != 0) throw new InvalidOperationException("Following another window checked a program.");

            approve = Open();
            approve.Focus(NavigationMethod.Tab);
            Press(window, Key.Enter, PhysicalKey.Enter);
            Wait(window, () => State(review) == "Signed in" && State(Rows(page)[5]) == "Signed in" && !explanation.IsVisible,
                "The approval did not check every account of the agent.");
            other.ExpectState("Signed in");
            if (window.StartingAgent || ConnectedFixture.State(window).Views.Count > 0)
                throw new InvalidOperationException("Approving must start no terminal.");

            // Every check that began before the change has to end first: it reads the program, and a status command
            // of the unchanged program may still be due. One check of each page is left unanswered until now.
            AgentStandIns.AnswerBusy.SetResult();
            Wait(window, () => page.ChecksIdle && other.ChecksIdle, "The checks of the two pages did not end.");
            var runs = AgentStandIns.FixtureRuns;
            File.AppendAllText(tool, "changed");
            Click(window, Find<Button>(page, "AgentReload"));
            Wait(window, () => State(Rows(page)[4]) == Needs && State(Rows(page)[5]) == Needs,
                "A changed program must be approved again.");
            review = Rows(page)[4];
            if (Part<TextBlock>(review, "AgentSignInReason_").Text != "The program changed since you approved it.")
                throw new InvalidOperationException("A changed program is not named.");
            if (AgentStandIns.FixtureRuns != runs) throw new InvalidOperationException("A changed program ran.");
            Open();
            if (!Texts(host.Surface!).Any(text => text.StartsWith("This file changed since you approved it.", StringComparison.Ordinal)))
                throw new InvalidOperationException("The change notice is missing.");
            host.Cancel();
            Wait(window, () => !host.IsOpen && !window.StartingAgent, "The dialog did not close.");
        }
        finally
        {
            AgentStandIns.ApprovalTools = null;
            if (Directory.Exists(approvals)) Directory.Delete(approvals, recursive: true);
        }
    }
}
