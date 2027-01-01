using AL.Modules;
using Avalonia.Threading;

namespace AL.Desktop;

/// <summary>
/// Starts the services of one set in the order of their steps and ends them in the reverse one. A step that fails is
/// reported once and does not stop the others. A host runs once.
/// </summary>
internal sealed class ServiceHost : IAsyncDisposable
{
    private readonly ModuleHost host;

    /// <param name="failed">Gets what was done to which step, and the failure.</param>
    internal ServiceHost(IReadOnlyList<ServiceStep> steps, Action<string, Exception> failed) =>
        host = new ModuleHost(steps.Select(step => new Registration(new(step.Name, "1.0.0", [], [], []),
            () => new Module(step, failed))).ToArray());

    internal Task StartAsync() => host.StartAsync(CancellationToken.None);

    public ValueTask DisposeAsync() => host.DisposeAsync();

    private sealed class Module(ServiceStep step, Action<string, Exception> failed) : IModuleLifetime
    {
        public ValueTask StartAsync(CancellationToken ct) => RunAsync(step.Start, "Start");
        public ValueTask StopAsync(CancellationToken ct) => RunAsync(step.End, "End");

        // The one place that brings a step to the thread of the interface: ModuleHost goes on from a pool thread
        // once a step has really waited.
        private async ValueTask RunAsync(Func<Task> action, string doing)
        {
            try
            {
                var ui = Dispatcher.UIThread;
                await (ui.CheckAccess() ? action() : ui.InvokeAsync(action)).ConfigureAwait(false);
            }
            catch (Exception failure)
            {
                failed($"{doing} {step.Name}", failure);
            }
        }
    }
}
