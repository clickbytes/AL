#if VARIANT_A
using AL.Runtime.Composition;
using AL.Runtime.Dispatch;
using AL.Session.Contracts;

namespace HostingSpike;

internal static class Bootstrap
{
    private sealed class Owner(Fixture state) : IModuleLifetime
    {
        public Handlers Handler { get; } = new(state, new LocalPublisher<ChangeNotice>(new Observer(state)));
        public ValueTask StartAsync(CancellationToken ct) => ValueTask.CompletedTask;
        public ValueTask StopAsync(CancellationToken ct) => ValueTask.CompletedTask;
    }

    private sealed class Routes : IModuleLifetime
    {
        private readonly LocalClient<ListSessions, SessionInfo[]> list;
        private readonly LocalClient<ClaimSession, SessionInfo> claim;
        public Gateway Gateway { get; }

        public Routes(Fixture state, Handlers owner)
        {
            list = new(owner, 4);
            claim = new(owner, 4);
            Gateway = new(state, list, claim);
        }

        public ValueTask StartAsync(CancellationToken ct) => ValueTask.CompletedTask;

        public async ValueTask StopAsync(CancellationToken ct)
        {
            try { await Task.WhenAll(list.DisposeAsync().AsTask(), claim.DisposeAsync().AsTask()); }
            finally { Gateway.Dispose(); }
        }
    }

    internal static async Task RunAsync(Fixture state, Func<Gateway, CancellationToken, Task> execute, CancellationToken ct)
    {
        var owner = new Owner(state);
        await using var host = new ModuleHost(
            new(new("owner", "1.0.0", [], [], ["sessions"]), () => owner),
            new(new("client", "1.0.0", [], ["sessions"], []), () => new Routes(state, owner.Handler)));
        await host.StartAsync(ct);
        await execute(host.Get<Routes>("client").Gateway, ct);
    }
}
#endif
