using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>The choices of the admission domain list, read from the session host.</summary>
internal sealed class LimitGroupSelection
{
    private readonly SettingsChoiceList list;
    private readonly AdmissionDomainPresenter presenter;
    private IReadOnlyList<AdmissionDomainChoice> choices = [];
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
            if (index < choices.Count && choices[index] is { Available: true } choice) Chosen?.Invoke(choice.Id);
        };
    }

    /// <summary>The next <see cref="Show"/> reads the domains again.</summary>
    internal void Forget() => choices = [];

    internal void Show(string? selected, bool online)
    {
        stored = selected;
        connected = online;
        if (!connected) Forget();
        if (!Render() && connected) _ = UiCommand.RunAsync(ReadAsync, "Read admission domains");
    }

    /// <summary>Shows what is known. False while the choices do not hold the stored value.</summary>
    private bool Render()
    {
        var index = Find(stored);
        if (index < 0)
        {
            // The stored value alone until the host has answered.
            list.Show([stored ?? "Automatic (local)"], 0, connected);
            return false;
        }
        list.Show(choices.Select(choice => choice.Label).ToArray(), index, connected: true,
            presenter.Phase is PresentationPhase.Error or PresentationPhase.Cancelled ? presenter.Summary : null);
        return true;
    }

    private int Find(string? id)
    {
        for (var i = 0; i < choices.Count; i++)
            if (choices[i].Id == id) return i;
        return -1;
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
