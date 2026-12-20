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
        const string unsupported = "This host does not support admission domains. Automatic uses local.";
        var choices = new List<AdmissionDomainChoice> { new(null, "Automatic (local)") };
        Details = [];
        try
        {
            var snapshot = await read(timeout.Token);
            timeout.Token.ThrowIfCancellationRequested();
            Summary = $"Root reserved slots: {snapshot.RootReservedSlots} of {snapshot.RootSlotLimit}";
            Details = snapshot.Domains.Select(domain =>
                $"{domain.Id} · Reserved {domain.ReservedSlots} · Limit {domain.SlotLimit} · Effective {domain.EffectiveSlotLimit}").ToArray();
            foreach (var domain in snapshot.Domains)
                choices.Add(new(domain.Id, domain.Id, domain.SlotLimit));
            Phase = choices.Count > 1 ? PresentationPhase.Ready : PresentationPhase.Empty;
        }
        catch (OperationCanceledException)
        {
            Phase = PresentationPhase.Cancelled;
            Summary = "Reading domain limits timed out.";
        }
        catch (InvalidOperationException failure) when (failure.Message is SessionErrorCodes.UnknownOp or SessionErrorCodes.InvalidSession or SessionErrorCodes.WrongChannel)
        {
            Phase = PresentationPhase.Empty;
            Summary = unsupported;
        }
        catch (Exception failure) when (failure is IOException or InvalidOperationException)
        {
            Phase = PresentationPhase.Error;
            Summary = $"Could not read domain limits. {failure.Message}";
        }

        if (selection is not null && !choices.Any(item => item.Id == selection))
            choices.Add(new(selection, $"{selection} (unavailable)", Available: false));
        Choices = choices;
        SelectedIndex = choices.FindIndex(item => item.Id == selection);
    }

    internal bool CanSetLimit(int index, decimal? value) =>
        Phase == PresentationPhase.Ready && At(index) is { Available: true, Id: not null } &&
        value is decimal slots && slots is >= 1 and <= 8 && slots == decimal.Truncate(slots);
}
