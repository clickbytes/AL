using AL.Runtime.Composition;
using AL.Session.Contracts;

namespace AL.SessionHost;

// A single composition per elected owner. The event consumer must outlive the last reap.
internal sealed class SessionModuleHost : IAsyncDisposable
{
    private const string Events = "al.session.events";
    private const string Control = "al.session.control";
    private readonly ModuleHost host;

    internal SessionModuleHost(ITerminalProvider provider, IExtensionTerminalProvider? extensionProvider = null,
        AgentRunRecorder? runs = null)
    {
        var sessions = new SessionDirectory(provider, extensionProvider, runs: runs);
        host = new ModuleHost(
            new Registration(new(Control, "1.0.0", [Events], [], ["session.control"]),
                () => new ControlModule(sessions, runs)),
            new Registration(new(Events, "1.0.0", [], [], ["session.events"]),
                () => new EventModule(sessions.Events)));
    }

    internal SessionDirectory Directory => host.Get<ControlModule>(Control).Directory;
    internal SessionActivity Activity => host.Get<EventModule>(Events).Activity;
    internal Task StartAsync(CancellationToken ct) => host.StartAsync(ct);
    public ValueTask DisposeAsync() => host.DisposeAsync();

    private sealed class ControlModule(SessionDirectory directory, AgentRunRecorder? runs) : IModuleLifetime
    {
        internal SessionDirectory Directory => directory;
        public ValueTask StartAsync(CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            _ = SessionControlRoute.Routes;
            return ValueTask.CompletedTask;
        }

        public async ValueTask StopAsync(CancellationToken ct)
        {
            try { await directory.ReapAsync(all: true); }
            finally
            {
                // The last ends are recorded before the host exits.
                if (runs is not null) await runs.DisposeAsync();
            }
        }
    }

    private sealed class EventModule : IModuleLifetime
    {
        internal SessionActivity Activity { get; } = new();
        private readonly SessionEventDispatcher dispatcher;
        internal EventModule(SessionEventBuffer events) => dispatcher = new(events, Activity);

        public ValueTask StartAsync(CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            dispatcher.Start();
            return ValueTask.CompletedTask;
        }

        public ValueTask StopAsync(CancellationToken ct) => dispatcher.DisposeAsync();
    }
}
