using AL.Agents;

namespace AL.Desktop;

/// <summary>Reaches the profile store off the UI thread. A test instance gets its own file.</summary>
internal sealed class AgentAccountStore(Func<AgentProfileStore> open, Func<Action, Task>? run = null)
{
    private readonly Func<Action, Task> run = run ?? Task.Run;

    internal static AgentAccountStore Default() => new(() => new AgentProfileStore(DefaultPath()));

    // Outside tests this is the file of AgentProfileStore.OpenDefault(), which SessionHost reads.
    internal static string DefaultPath() => Path.Combine(
        DesktopDataFolder.Resolve("Agents", "AL-agent-tests", "The agent profiles folder is unavailable.", out _),
        "profiles.json");

    internal async Task<T> RunAsync<T>(Func<AgentProfileStore, T> work)
    {
        T result = default!;
        await run(() => result = work(open()));
        return result;
    }
}
