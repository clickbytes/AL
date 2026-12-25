using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>The choices of the limit group list, read from the session host.</summary>
internal sealed class LimitGroupSelection
{
    private readonly SettingsChoiceList list;
    private readonly AdmissionDomainPresenter presenter;
    private IReadOnlyList<AdmissionDomainChoice> choices = [];
    private AdmissionDomainChoice[] offered = [];
    private string? stored;
    private bool connected;
    private bool reading;

    /// <summary>A domain id, or null for Automatic.</summary>
    internal event Action<string?>? Chosen;

    internal LimitGroupSelection(SettingsChoiceList list, Func<CancellationToken, Task<TerminalDomainsSnapshot>> read)
    {
        this.list = list;
        presenter = new AdmissionDomainPresenter(read);
        list.Selected += index =>
        {
            if (index < offered.Length && offered[index] is { Available: true } choice) Chosen?.Invoke(choice.Id);
        };
    }

    /// <summary>The next <see cref="Show"/> reads the domains again.</summary>
    internal void Forget() => choices = [];

    internal void Show(string? selected, bool online)
    {
        stored = selected;
        connected = online;
        if (!connected) Forget();
        if (!Render() && connected) _ = UiCommand.RunAsync(ReadAsync, "Read limit groups");
    }

    /// <summary>Shows what is known. False while the choices do not hold the stored value.</summary>
    private bool Render()
    {
        offered = choices.Where(choice => LimitGroups.Offers(choice.Id, stored)).ToArray();
        var index = Array.FindIndex(offered, choice => choice.Id == stored);
        if (index < 0)
        {
            // The stored value alone until the host has answered.
            list.Show([LimitGroups.Label(stored)], 0, connected);
            return false;
        }
        // The unchosen group is named like the standard one here; only the limits dialog tells them apart.
        list.Show(offered.Select(choice => choice.Id is null ? LimitGroups.Label(null) : choice.Label).ToArray(), index, connected: true,
            presenter.Phase is PresentationPhase.Error or PresentationPhase.Cancelled ? presenter.Summary : null);
        return true;
    }

    private async Task ReadAsync()
    {
        if (reading) return;
        reading = true;
        try { await presenter.LoadAsync(stored, CancellationToken.None); }
        finally { reading = false; }
        // The stored value or the connection can have changed while the host answered. A read never starts another.
        choices = connected ? presenter.Choices : [];
        Render();
    }
}
