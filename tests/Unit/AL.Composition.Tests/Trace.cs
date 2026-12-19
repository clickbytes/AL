using AL.Runtime.Composition;

namespace AL.Composition.Tests;

internal sealed class Trace
{
    private readonly List<string> _events = [];

    public Registration Register(
        string id,
        Func<CancellationToken, ValueTask>? start = null,
        Func<ValueTask>? stop = null) =>
        new(new ModuleDescriptor(id, "1.0.0", [], [], []), () =>
        {
            _events.Add("create " + id);
            return new Probe(ct =>
            {
                _events.Add("start " + id);
                return start?.Invoke(ct) ?? ValueTask.CompletedTask;
            }, () =>
            {
                _events.Add("stop " + id);
                return stop?.Invoke() ?? ValueTask.CompletedTask;
            });
        });

    public void Expect(params string[] events) =>
        Check.That(_events.SequenceEqual(events), $"Unexpected trace [{string.Join(", ", _events)}]");

    internal sealed class Probe(
        Func<CancellationToken, ValueTask> start,
        Func<ValueTask> stop) : IModuleLifetime
    {
        public ValueTask StartAsync(CancellationToken ct) => start(ct);

        public ValueTask StopAsync(CancellationToken ct)
        {
            Check.That(!ct.CanBeCanceled, "Cleanup inherited a cancellation token.");
            return stop();
        }
    }
}
