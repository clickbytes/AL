using AL.Workspaces;

namespace AL.Desktop;

internal static class PaneDisplayNames
{
    /// <summary>The names of the panes of a screen by what each shows and what the person called it.</summary>
    internal static IReadOnlyDictionary<Guid, string> For(WorkspaceLayout layout,
        IReadOnlyDictionary<Guid, Pane> panes, IReadOnlyDictionary<Guid, string> custom, Func<Guid, string?> account) =>
        Resolve(layout.Panes.Select(leaf =>
        {
            var id = leaf.PaneId;
            var session = panes.GetValueOrDefault(id)?.Controller.Current;
            var label = session is null ? null : account(session.Id);
            return (id, custom.GetValueOrDefault(id) is { } name ? AgentPaneTitle.Named(name, label) : null,
                session is null ? null : AgentPaneTitle.Compose(session.Shell, label));
        }));

    internal static IReadOnlyDictionary<Guid, string> Resolve(
        IEnumerable<(Guid Id, string? CustomName, string? ShellLabel)> panes)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        var names = new Dictionary<Guid, string>();
        foreach (var (id, customName, shellLabel) in panes)
        {
            if (customName is not null)
                names.Add(id, customName);
            else if (shellLabel is not null)
            {
                var occurrence = counts.GetValueOrDefault(shellLabel) + 1;
                counts[shellLabel] = occurrence;
                names.Add(id, occurrence == 1 ? shellLabel : $"{shellLabel} · {occurrence}");
            }
        }
        return names;
    }
}
