using AL.Contracts;
using AL.Runtime.Composition;
using Modules;

namespace AL.Runtime.Modules;

internal sealed class GridModule : IModuleLifetime, IHandler<CountCells,int>
{
    private bool ready;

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

    public Task<int> HandleAsync(CountCells request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (!ready) throw new ModuleError("module_stopped");
        Validate(request);
        return Task.FromResult(checked(request.Columns * request.Rows));
    }

    internal static void Validate(CountCells request)
    {
        if (request is not { Columns: > 0 and <= 32767, Rows: > 0 and <= 32767 })
            throw new ModuleError("invalid_grid");
    }
}
