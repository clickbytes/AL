using System.Globalization;

namespace AL.Commands;

public interface IAlcTarget
{
    void Validate(Capability capability, AlcIntent intent);
    int ReadInteger(string id);
    void WriteInteger(string id, int value);
    ValueTask<int> ApplyIntegerAsync(string id, int? value, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        if (value is int number) WriteInteger(id, number);
        return ValueTask.FromResult(ReadInteger(id));
    }
    string ReadChoice(string id);
    void WriteChoice(string id, string value);
    Task<string> InvokeAsync(string id, CancellationToken cancellation);
}

public static class AlcDispatcher
{
    public static async Task<string> ExecuteAsync(AlcPlan plan, IAlcTarget target,
        CancellationToken cancellation = default)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(target);
        cancellation.ThrowIfCancellationRequested();

        var (capability, value, intent) = plan;
        if (capability is null || string.IsNullOrWhiteSpace(capability.Id))
            throw new InvalidOperationException("Command capability is missing.");

        var valid = (capability.Kind, intent, value) switch
        {
            (CapabilityKind.Integer or CapabilityKind.Choice, AlcIntent.Read, null) => true,
            (CapabilityKind.Action, AlcIntent.Invoke, null) => true,
            (CapabilityKind.Integer, AlcIntent.Write, int size) =>
                !capability.IsReadOnly && size >= capability.Minimum && size <= capability.Maximum,
            (CapabilityKind.Choice, AlcIntent.Write, string choice) =>
                !capability.IsReadOnly && capability.Choices?.Contains(choice, StringComparer.Ordinal) == true,
            _ => false,
        };
        if (!valid)
            throw new InvalidOperationException("Command intent or value does not match the capability.");

        target.Validate(capability, intent);
        cancellation.ThrowIfCancellationRequested();

        var id = capability.Id;
        switch (capability.Kind)
        {
            case CapabilityKind.Integer:
                var number = await target.ApplyIntegerAsync(id, value as int?, cancellation).ConfigureAwait(false);
                return $"{id} = {number.ToString(CultureInfo.InvariantCulture)}";
            case CapabilityKind.Choice:
                if (value is string choice) target.WriteChoice(id, choice);
                var effective = target.ReadChoice(id).Replace("\\", "\\\\").Replace("\"", "\\\"");
                return $"{id} = \"{effective}\"";
            case CapabilityKind.Action:
                return await target.InvokeAsync(id, cancellation).ConfigureAwait(false);
            default:
                throw new InvalidOperationException("Unsupported capability kind.");
        }
    }
}
