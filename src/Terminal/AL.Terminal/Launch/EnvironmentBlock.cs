namespace AL.Terminal;

/// <summary>The Unicode environment block of CreateProcessW: sorted, with one entry per name.</summary>
internal static class EnvironmentBlock
{
    internal static char[] Build(IEnumerable<KeyValuePair<string, string>> variables)
    {
        var entries = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in variables)
        {
            if (name.Length == 0 || name.AsSpan().ContainsAny('=', '\0') || value.Contains('\0'))
                throw new ArgumentException("Invalid environment variable.", nameof(variables));
            entries[name] = value;
        }
        return (string.Concat(entries.Select(entry => $"{entry.Key}={entry.Value}\0")) + "\0").ToCharArray();
    }
}
