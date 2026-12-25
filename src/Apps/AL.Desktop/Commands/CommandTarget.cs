namespace AL.Desktop;

// A palette, menu or console prompt must retain the original pane even for observers
// (no writer). Once a change is observed, going back to that pane cannot revive it.
internal sealed class CommandTarget(SessionController owner, Guid? view, long revision)
{
    private readonly Guid generation = owner.Generation;
    private readonly Guid? sessionId = owner.Current?.Id;
    private readonly long activation = owner.Activation;
    private readonly long? epoch = owner.Current?.Epoch;
    private string? invalidation;

    internal Guid? View => view;
    internal SessionTarget? Writer { get; } = owner.ActiveWriter;

    internal string? Blocker(SessionController current, Guid? selected, long version, bool closing)
    {
        if (invalidation is not null) return invalidation;
        if (closing || current != owner || view != selected || revision != version ||
            generation != current.Generation || activation != current.Activation || sessionId != current.Current?.Id)
            return invalidation = "The selected screen changed. Reopen the AL command console to select the current target.";
        if (Writer != current.ActiveWriter || epoch != current.Current?.Epoch)
            return invalidation = "Terminal control changed. Reopen the AL command console to select the current target.";
        return null;
    }
}
