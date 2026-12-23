using AL.Agents;

namespace AL.Desktop;

/// <summary>Reaches the profile store off the UI thread.</summary>
internal sealed class AgentAccountStore(Func<AgentProfileStore> open, Func<Action, Task>? run = null)
{
    private readonly Func<Action, Task> run = run ?? Task.Run;

    // SessionHost opens the same file.
    internal static AgentAccountStore Default() => new(AgentProfileStore.OpenDefault);

    internal async Task<T> RunAsync<T>(Func<AgentProfileStore, T> work)
    {
        T result = default!;
        await run(() => result = work(open()));
        return result;
    }
}
