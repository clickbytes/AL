using AL.Session.Contracts;

namespace AL.Desktop;

internal sealed class OverviewCapacityPresenter
{
    private CancellationTokenSource? active;
    internal Guid Generation { get; private set; }
    internal PresentationPhase Phase { get; private set; } = PresentationPhase.Empty;

    internal void Clear()
    {
        var pending = active;
        active = null;
        Generation = Guid.Empty;
        Phase = pending is null ? PresentationPhase.Empty : PresentationPhase.Cancelled;
        pending?.Cancel();
    }

    internal async Task RefreshAsync(Guid generation, Func<CancellationToken, Task<TerminalDomainsSnapshot>> read,
        Action<string> publish)
    {
        Clear();
        using var request = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        active = request;
        Generation = generation;
        Phase = PresentationPhase.Loading;
        try
        {
            publish("Reading group capacity…");
            var snapshot = await read(request.Token);
            if (request != active) return;
            request.Token.ThrowIfCancellationRequested();
            var lines = snapshot.Domains.Select(domain =>
                $"{LimitGroups.Label(domain.Id)}: {domain.ReservedSlots}/{domain.EffectiveSlotLimit} terminals");
            Phase = snapshot.Domains.Length > 0 ? PresentationPhase.Ready : PresentationPhase.Empty;
            publish(string.Join("\n", lines.Prepend("Limit group capacity")));
        }
        catch (Exception failure) when (failure is OperationCanceledException or InvalidOperationException or IOException)
        {
            if (request != active) return;
            Phase = failure is OperationCanceledException ? PresentationPhase.Cancelled : PresentationPhase.Error;
            publish("Limit group capacities unknown.");
        }
        finally
        {
            if (request == active) active = null;
        }
    }
}
