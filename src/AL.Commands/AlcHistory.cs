using System.Globalization;

namespace AL.Commands;

public sealed record AlcHistoryEntry(string Command, Guid? ViewId);

public sealed class AlcHistory
{
    public const int Capacity = 50;

    private readonly CapabilityRegistry registry;
    private readonly List<AlcHistoryEntry> entries = [];

    public AlcHistory(CapabilityRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        this.registry = registry;
        Entries = entries.AsReadOnly();
    }

    public IReadOnlyList<AlcHistoryEntry> Entries { get; }

    // Call after the target reports a successful execution. History never accepts input or output text.
    public bool RecordSuccess(AlcPlan plan, Guid? viewId = null)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var (capability, value, intent) = plan;
        if (capability is null || string.IsNullOrEmpty(capability.Id) ||
            !ReferenceEquals(registry.Find(capability.Id), capability))
            return false;

        var id = capability.Id;
        var command = (capability.Kind, intent, value) switch
        {
            (CapabilityKind.Integer or CapabilityKind.Choice, AlcIntent.Read, null) => id,
            (CapabilityKind.Action, AlcIntent.Invoke, null) => id,
            (CapabilityKind.Integer, AlcIntent.Write, int size) =>
                $"{id} = {size.ToString(CultureInfo.InvariantCulture)}",
            (CapabilityKind.Choice, AlcIntent.Write, string choice)
                when capability.Choices?.Contains(choice, StringComparer.Ordinal) == true =>
                $"{id} = \"{choice.Replace("\\", "\\\\").Replace("\"", "\\\"")}\"",
            _ => null,
        };
        if (command is null)
            return false;

        try
        {
            if (AlcParser.Parse(command, registry) != plan)
                return false;
        }
        catch (AlcParseException)
        {
            return false;
        }

        entries.Insert(0, new(command, capability.Scope == CapabilityScope.View ? viewId : null));
        if (entries.Count > Capacity)
            entries.RemoveAt(Capacity);
        return true;
    }

    public void Clear() => entries.Clear();
}
