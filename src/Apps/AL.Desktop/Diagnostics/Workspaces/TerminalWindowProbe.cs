using AL.Session.Client;
using static AL.Desktop.ProbeSteps;

namespace AL.Desktop;

/// <summary>What a person does in the terminal window with real shells, on a host of its own.</summary>
internal static class TerminalWindowProbe
{
    internal static async Task<string> RunAsync(string path, string instance)
    {
        Environment.SetEnvironmentVariable("AL_SESSION_INSTANCE", instance);
        // These checks start many shells, so they have their own time.
        using var budget = new CancellationTokenSource(TimeSpan.FromSeconds(150));
        var token = budget.Token;
        await using var client = await SessionClient.OpenAsync(token);
        Require((await client.ListAsync(token)).Length == 0, "the window checks start with an empty host");
        var session = await TerminalSessionProbe.CheckAsync(client, path, token);
        var pane = await AgentPaneProbe.CheckRestoredAsync(client, token);
        var split = await AgentPaneProbe.CheckSplitAsync(client, token);
        var control = await PaneControlProbe.CheckAsync(client, token);
        return $"{control} {session} {pane} {split}";
    }
}
