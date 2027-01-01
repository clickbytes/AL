using AL.Agents;
using AL.Desktop;

internal static class AgentLaunchCoordinatorChecks
{
    internal static async Task RunAsync()
    {
        await using var host = new SessionController();
        var life = new StandInLife();
        var notices = new StandInNotices();
        var cli = new TerminalLaunch(host, new SettingsPresenter(() => throw new InvalidOperationException()),
            new(), life, new StandInActivePane(host), new StandInOpener(), notices, () => throw Unexpected());
        var phases = new WindowPhases();
        var request = new AgentLaunch(Guid.NewGuid());
        var saved = Guid.NewGuid();
        Guid? destination = null;
        var focused = false;
        var launch = new AgentLaunchCoordinator(host, life, phases, cli, _ => throw Unexpected(), notices,
            (_, _) => throw Unexpected(), new(
                pane => { destination = pane; return (_, _) => throw Unexpected(); },
                axis => axis == WorkspaceAxis.Vertical ? (_, _) => throw Unexpected() : null, "no space",
                () => focused = true, () => throw Unexpected(), () => throw Unexpected()));

        await launch.SplitWithAgentAsync(request, WorkspaceAxis.Horizontal);
        Check(notices.Texts is ["no space"] && !focused, "refuse the split without moving focus");
        await launch.SplitWithAgentAsync(request, WorkspaceAxis.Vertical);
        Check(focused && notices.Texts.Last() == "Connect to the session host first.", "focus before asking");
        cli.Discovering = true;
        await launch.StartAgentAsync(request, saved);
        await launch.StartAgentShellAsync(request.ProfileId);
        Check(!await launch.ApproveAgentProgramAsync(AgentCatalog.BuiltIn.Adapters.First().Id), "approval blocked");
        Check(cli.Discovering && destination == saved && notices.Texts.Count == 5 &&
            notices.Texts.Skip(2).All(text => text == "Finish the current launch or host operation first."),
            "the same guard for saved panes, shells and approval");
        cli.Discovering = false;
        life.Ending = true;
        await launch.StartAgentAsync(request);
        Check(!cli.Discovering && notices.Texts.Count == 5, "no new work or notices on close");
    }

    private static Exception Unexpected() => new InvalidOperationException("Unexpected launch or dialog.");

    private static void Check(bool condition, string what)
    {
        if (!condition) throw new InvalidOperationException("Agent launch coordinator: " + what);
    }
}
