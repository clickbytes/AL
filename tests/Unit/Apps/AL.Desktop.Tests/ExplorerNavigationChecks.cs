using AL.Desktop;

internal static class ExplorerNavigationChecks
{
    internal static async Task RunAsync()
    {
        await using var host = new SessionController();
        TreeAndPlaces(host);
        await SwitchWindowAsync(host);
        await SelectPaneAsync(host);
    }

    private static void TreeAndPlaces(SessionController host)
    {
        var own = new StandInWindow(host);
        var other = new StandInWindow(host);
        own.Others.Add(other);
        own.Workspace.DisplayName = "Local";
        other.Workspace.DisplayName = "Remote";
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var left = own.Add(first);
        var right = other.Add(second);
        var local = new ExplorerLabels(new(), new(), new(), new());
        var remote = new ExplorerLabels(new(), new(), new(), new());
        local.ScreenNames.Set(left.Screen, "Build");
        remote.Identities.Names[right.Pane] = "Runner";
        var accounts = new AgentAccounts(new(), () => throw new InvalidOperationException("Unexpected account lookup."));
        var tree = new ExplorerTree(own, accounts, new(), window => window == own ? local : remote);
        var nodes = tree.Items();
        Check(nodes.Count == 6 && nodes[1].Title == "Build" && nodes[2].Active && !nodes[5].Active &&
            nodes[5].Owner == other && nodes[5].Pane == right.Pane, "labels and active panes use the correct owner");
        var places = tree.Places();
        Check(places[first] == new TerminalPlace("Local", 1, null) && places[second] == new TerminalPlace("Remote", 1, "Runner"),
            "terminal locations use the pane name of their window");
        Check(ExplorerNodeName.Exists(own, left.Screen, left.Pane) && !ExplorerNodeName.Exists(other, left.Screen, left.Pane),
            "rename is scoped to an existing pane in the owning window");
        using var restoring = other.Phases.Enter(WindowPhase.RestoringLayout, reason => throw new InvalidOperationException(reason));
        Check(tree.Items().Count == 3 && !tree.Places().ContainsKey(second) &&
            !ExplorerNodeName.Exists(other, right.Screen, right.Pane), "a restoring window is excluded from lookup and rename");
    }

    private static async Task SwitchWindowAsync(SessionController host)
    {
        var own = new StandInWindow(host);
        var other = new StandInWindow(host);
        own.Others.Add(other);
        var session = Guid.NewGuid();
        var (screen, pane) = other.Add(session);
        Check(!await own.TryGoToSessionAsync(Guid.NewGuid()) && other.Steps.Steps.Count == 0,
            "no pane means no navigation");
        Check(await own.TryGoToSessionAsync(session) && own.Steps.Steps.Count == 0 &&
            other.Steps.Steps.SequenceEqual(["leave page", "forward", $"screen {screen}", $"focus {pane}", "restore focus"]),
            "the existing attachment receives the navigation and keyboard");
        other.Steps.Steps.Clear();
        other.State.DisplayedScreen = null;
        Check(await own.TryGoToSessionAsync(session) &&
            other.Steps.Steps.SequenceEqual(["leave page", "forward", $"screen {screen}", "restore focus"]),
            "a stale screen cannot receive pane focus");
    }

    private static async Task SelectPaneAsync(SessionController host)
    {
        var own = new StandInWindow(host);
        var other = new StandInWindow(host);
        own.Others.Add(other);
        var id = Guid.NewGuid();
        var (screen, pane) = own.Add(id);
        other.Add(id);
        var selected = ExplorerNavigation.FindTerminal(own, id);
        Check(selected is { } node && node.Owner == own && node.Screen == screen && node.Pane == pane,
            "an existing attachment in the current window wins");
        var screens = new ScreenLayoutState();
        screens.Select(screen, [screen]);
        var collapsed = 0;
        var visible = true;
        var navigation = new ExplorerNavigation(own, screens, () => visible, () => collapsed++);
        await navigation.OpenAsync(selected!);
        Check(own.Steps.Steps.SequenceEqual(["forward", "leave page", $"activate {pane}", $"activate {pane}", "restore focus"])
            && collapsed == 1, "a visible pane is selected without replacing the split");
        own.Steps.Steps.Clear();
        visible = false;
        await navigation.OpenAsync(selected!);
        Check(own.Steps.Steps.Count == 0, "an invisible window ignores clicks");
        visible = true;
        var (next, _) = own.Add(Guid.NewGuid());
        await navigation.SelectAsync(selected! with { Screen = next });
        Check(own.Steps.Steps.SequenceEqual([$"screen {next}"]) && collapsed == 1,
            "a stale selection after awaiting navigation does not steal focus");
        own.Steps.Steps.Clear();
        using var restoring = own.Phases.Enter(WindowPhase.RestoringLayout, reason => throw new InvalidOperationException(reason));
        Check(ExplorerNavigation.FindTerminal(own, id)?.Owner == other, "a restoring window is skipped");
        await navigation.OpenAsync(selected!);
        Check(own.Steps.Steps.Count == 0, "a click during restoration leaves the window alone");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("Explorer navigation: " + message);
    }
}
