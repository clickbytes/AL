using System.Collections.Frozen;

namespace AL.Agents;

/// <summary>Finds an adapter by ID. Adding a CLI means adding its adapter to <see cref="BuiltIn"/>.</summary>
public sealed class AgentCatalog
{
    private readonly FrozenDictionary<string, IAgentAdapter> byId;

    public AgentCatalog(IEnumerable<IAgentAdapter> adapters)
    {
        ArgumentNullException.ThrowIfNull(adapters);
        Adapters = [.. adapters];
        foreach (var adapter in Adapters)
            if (adapter.Id.Length is 0 or > 24 || !adapter.Id.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-'))
                throw new ArgumentException($"Invalid adapter ID: {adapter.Id}", nameof(adapters));
        if (Adapters.DistinctBy(adapter => adapter.Id).Count() != Adapters.Count)
            throw new ArgumentException("Adapter IDs must be unique.", nameof(adapters));
        byId = Adapters.ToFrozenDictionary(adapter => adapter.Id, StringComparer.Ordinal);
    }

    public static AgentCatalog BuiltIn { get; } = new([new ClaudeCodeAdapter(), new CodexAdapter()]);

    public IReadOnlyList<IAgentAdapter> Adapters { get; }

    public IAgentAdapter? Find(string? id) => id is null ? null : byId.GetValueOrDefault(id);
}
