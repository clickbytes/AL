using AL.Session.Contracts;

namespace AL.Desktop;

internal sealed record AdmissionDomainChoice(string? Id, string Label, int? Limit = null, bool Available = true);

internal sealed class AdmissionDomainPresenter(Func<CancellationToken, Task<TerminalDomainsSnapshot>> read)
{
    internal PresentationPhase Phase { get; private set; } = PresentationPhase.Empty;
    internal string Summary { get; private set; } = "";
    internal IReadOnlyList<string> Details { get; private set; } = [];
    internal IReadOnlyList<AdmissionDomainChoice> Choices { get; private set; } = [];
    internal int SelectedIndex { get; private set; } = -1;
    internal AdmissionDomainChoice? At(int index) => index >= 0 && index < Choices.Count ? Choices[index] : null;

    internal async Task LoadAsync(string? selection, CancellationToken lifetime)
    {
        if (Phase == PresentationPhase.Loading) return;
        Phase = PresentationPhase.Loading;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        var choices = new List<AdmissionDomainChoice> { new(null, $"Automatic · {LimitGroups.Label(null)}") };
        Details = [];
        try
        {
            var snapshot = await read(timeout.Token);
            timeout.Token.ThrowIfCancellationRequested();
            Summary = $"Terminals reserved on this computer: {snapshot.RootReservedSlots} of {snapshot.RootSlotLimit}";
            Details = snapshot.Domains.Select(domain =>
                $"{LimitGroups.Label(domain.Id)} · Reserved {domain.ReservedSlots} · Limit {domain.SlotLimit} · Effective {domain.EffectiveSlotLimit}").ToArray();
            foreach (var domain in snapshot.Domains)
                choices.Add(new(domain.Id, LimitGroups.Label(domain.Id), domain.SlotLimit));
            Phase = choices.Count > 1 ? PresentationPhase.Ready : PresentationPhase.Empty;
        }
        catch (OperationCanceledException)
        {
            Phase = PresentationPhase.Cancelled;
            Summary = "Reading group limits timed out.";
        }
        // Every failure, also a malformed reply, must leave Loading: nothing could be read again otherwise.
        catch (Exception failure)
        {
            Phase = PresentationPhase.Error;
            Summary = $"Could not read group limits. {failure.Message}";
        }

        if (selection is not null && !choices.Any(item => item.Id == selection))
            choices.Add(new(selection, $"{LimitGroups.Label(selection)} (unavailable)", Available: false));
        Choices = choices;
        SelectedIndex = choices.FindIndex(item => item.Id == selection);
    }

    internal bool CanSetLimit(int index, decimal? value) =>
        Phase == PresentationPhase.Ready && At(index) is { Available: true, Id: not null } &&
        value is decimal slots && slots is >= 1 and <= 8 && slots == decimal.Truncate(slots);
}
