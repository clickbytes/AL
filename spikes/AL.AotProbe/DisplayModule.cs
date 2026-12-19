using Modules;

namespace AL.AotProbe;

internal sealed class DisplayModule : ISubscriber<GridMeasured>
{
    public int? LastCellCount { get; private set; }

    public Task OnAsync(GridMeasured message, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        LastCellCount = message.Cells;
        return Task.CompletedTask;
    }
}
