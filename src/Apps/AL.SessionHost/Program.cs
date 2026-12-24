using AL.Agents;
using AL.Session.Transport;

namespace AL.SessionHost;

internal static class Program
{
    private static Task<int> Main(string[] args) => args.Length != 0
        ? Task.FromResult(2)
        : HostFailureLog.RunAsync(HostFailureLog.OpenDefault(), HostAsync);

    private static async Task<int> HostAsync()
    {
        // Before any terminal starts: ordinary shells inherit the environment of the host.
        InheritedAccount.Clear();
        var installation = new Installation();
        using var election = new Mutex(false, installation.Name, out bool first);
        if (!first) return 0;
        await using var modules = new SessionModuleHost(new AL.Terminal.WindowsTerminalProvider(),
            new AL.Terminal.WindowsExtensionTerminalProvider(), new AgentRunRecorder(AgentRunStore.OpenDefault()));
        await modules.StartAsync(CancellationToken.None);
        var sessions = modules.Directory;
        var lifetime = new OwnerLifetime(sessions, () => Environment.TickCount64);
        var listeners = new Listeners(installation.Control, installation.Data, installation.Authenticate,
            new ClientRegistry(sessions), lifetime);
        using var stop = new CancellationTokenSource();
        Task[] workers = [];
        try
        {
            workers = listeners.Start(stop.Token);
            while (true)
            {
                await Task.Delay(250);
                await sessions.ReapAsync();
                if (workers.Any(w => w.IsCompleted)) return 3;
                if (lifetime.TryExpire()) return 0;
            }
        }
        finally
        {
            stop.Cancel();
            await Listeners.EndAsync(workers);
        }
    }
}
