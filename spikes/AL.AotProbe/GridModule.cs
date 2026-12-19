using Modules;

namespace AL.AotProbe;

internal sealed class GridModule : IHandler<CountCells, int>
{
    public Task<int> HandleAsync(CountCells request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (request is not { Columns: > 0 and <= 32767, Rows: > 0 and <= 32767 })
            throw new ModuleError("invalid_grid");

        return Task.FromResult(request.Columns * request.Rows);
    }
}
