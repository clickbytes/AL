namespace AL.Desktop;

internal static class PaneDisplayNames
{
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
