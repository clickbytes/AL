using AL.Desktop;
using AL.Session.Contracts;

internal static class AgentTabStatusChecks
{
    internal static async Task RunAsync()
    {
        await using var host = new SessionController();
        var own = new StandInWindow(host);
        var other = new StandInWindow(host);
        own.Others.Add(other);
        var first = Bind(own);
        var second = Bind(other);
        Check(own.All.SessionsOf(own.Workspace.Id).SequenceEqual([first]) &&
            own.All.SessionsOf(other.Workspace.Id).SequenceEqual([second]), "each workspace uses its own panes");

        var states = new AgentStates();
        var redraw = new StandInRedraw();
        var life = new StandInLife();
        var waiting = 0;
        using var tabs = new AgentTabStatus(states, own, life, redraw);
        tabs.Start(() => waiting++);
        tabs.Start(() => waiting++);
        states.Report(host, [new(first, new(ProgramState.Blocked, null, null, null, 2))]);
        Check(waiting == 1 && redraw.Asked is ["window", "screen tabs"], "a repeated open registers once");
        life.Ending = true;
        states.Report(host, []);
        Check(waiting == 1 && redraw.Asked.Count == 2, "closing suppresses redraw");
        tabs.Dispose();
        life.Ending = false;
        states.Report(host, null);
        Check(waiting == 1 && redraw.Asked.Count == 2, "disposed monitor unsubscribes");
    }

    private static Guid Bind(StandInWindow window)
    {
        var id = Guid.NewGuid();
        var screen = Guid.NewGuid();
        var pane = new WorkspacePane(Guid.NewGuid(), id);
        if (!WorkspaceLayout.TryRestore(pane, pane.PaneId, out var layout))
            throw new InvalidOperationException("The saved pane was invalid.");
        window.State.Layouts.Add(screen, layout);
        window.Screens.Add(screen);
        return id;
    }

    private static void Check(bool condition, string what)
    {
        if (!condition) throw new InvalidOperationException("Agent tab status: " + what);
    }
}
