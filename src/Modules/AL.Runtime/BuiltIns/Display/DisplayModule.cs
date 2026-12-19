using AL.Contracts;
using AL.Runtime.Composition;
using Modules;

namespace AL.Runtime.Modules;

internal sealed class DisplayModule : IModuleLifetime, ISubscriber<GridMeasured>
{
    private bool ready;
    private int last;
    internal int Last => Volatile.Read(ref last);

    public ValueTask StartAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ready = true;
        return ValueTask.CompletedTask;
    }

    public ValueTask StopAsync(CancellationToken ct)
    {
        ready = false;
        return ValueTask.CompletedTask;
    }

    public Task OnAsync(GridMeasured message, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!ready) throw new ModuleError("module_stopped");
        Volatile.Write(ref last, message.Cells);
        return Task.CompletedTask;
    }
}
