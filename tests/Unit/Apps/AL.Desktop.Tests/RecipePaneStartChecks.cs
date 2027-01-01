using AL.Desktop;
using AL.Workspaces;

internal static class RecipePaneStartChecks
{
    internal static async Task RunAsync()
    {
        await using var host = new SessionController();
        var window = new StandInWindow(host);
        var (screen, id) = window.Add(Guid.NewGuid());
        var shell = new WorkspacePaneSnapshot(id, "cmd");
        var agent = new WorkspacePaneSnapshot(id, "generic", AgentProfileId: Guid.NewGuid());
        var bound = shell;
        var life = new StandInLife();
        var commands = new StandInCommands();
        var starts = new List<string>();
        var launch = new RecipePaneStart(window.Panes, life, commands, _ => bound,
            (_, pane) => Started($"agent {pane}"), (tab, pane, folder) => Started($"{tab} {pane} {folder}"));

        if (!await launch.OpenAsync(shell, "here") || await launch.OpenAsync(agent, "elsewhere"))
            throw new InvalidOperationException("The saved profile must still match its binding.");
        bound = agent;
        if (await launch.OpenAsync(shell, "here") || !await launch.OpenAsync(agent, "elsewhere"))
            throw new InvalidOperationException("Only a newly bound agent may start.");
        life.Ending = true;
        if (await launch.OpenAsync(agent, "elsewhere") ||
            !starts.SequenceEqual([$"{screen} {id} here", $"agent {id}"]))
            throw new InvalidOperationException("A closing workspace may not start another process.");

        Task<bool> Started(string target)
        {
            starts.Add(target);
            return Task.FromResult(true);
        }
    }
}
