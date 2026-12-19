using AL.Contracts;
using Modules;

namespace AL.Runtime.Dispatch;

// Keep computation and publication in the same serialized mailbox turn.
internal sealed class Measurement(IHandler<CountCells,int> counter, IPublisher<GridMeasured> events)
    : IHandler<CountCells,int>
{
    public async Task<int> HandleAsync(CountCells request, CancellationToken ct)
    {
        var count = await counter.HandleAsync(request, ct).ConfigureAwait(false);
        await events.PublishAsync(new(count), ct).ConfigureAwait(false);
        return count;
    }
}
