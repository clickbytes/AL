namespace AL.Desktop;

internal sealed record ContextAction(string Id, string Title, string Aliases, Func<Task> Run);
internal sealed record ContextText(string Original, string Value, bool Local);

/// <summary>Desktop providers return deferred actions. Detection never hands pane contents to another process.</summary>
internal sealed class ContextActionRegistry
{
    private readonly List<Func<ContextText, IEnumerable<ContextAction>>> providers = [];

    internal void Register(Func<ContextText, IEnumerable<ContextAction>> detect) => providers.Add(detect);

    internal IEnumerable<ContextAction> For(string text, bool local)
    {
        if (string.IsNullOrWhiteSpace(text)) return [];
        var source = new ContextText(text, text.Trim(), local);
        return providers.SelectMany(match => match(source)).DistinctBy(action => action.Id, StringComparer.OrdinalIgnoreCase);
    }
}
