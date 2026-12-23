using System.Collections.Frozen;

namespace AL.Agents;

/// <summary>Environment changes for one process. Variable names ignore case, as on Windows.</summary>
public sealed class AgentEnvironment
{
    public AgentEnvironment(IEnumerable<KeyValuePair<string, string>> set, IEnumerable<string> remove)
    {
        Set = set.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
        Remove = remove.ToFrozenSet(StringComparer.OrdinalIgnoreCase);
        if (Set.Keys.Any(Remove.Contains))
            throw new ArgumentException("A variable cannot be both set and removed.", nameof(remove));
    }

    public IReadOnlyDictionary<string, string> Set { get; }
    public IReadOnlySet<string> Remove { get; }

    /// <summary>Returns a changed copy and leaves the source untouched.</summary>
    public Dictionary<string, string> ApplyTo(IEnumerable<KeyValuePair<string, string>> source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, value) in source)
            if (!Remove.Contains(name)) result[name] = value;
        foreach (var (name, value) in Set) result[name] = value;
        return result;
    }
}
