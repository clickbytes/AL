using System.Text.Json;
using System.Text.Json.Serialization;

namespace AL.Commands;

internal sealed record CapabilitySchema(int Version, IReadOnlyList<Capability> Capabilities)
{
    internal static string Export(IReadOnlyList<Capability> entries) =>
        JsonSerializer.Serialize(new CapabilitySchema(1, entries), CapabilityJson.Default.CapabilitySchema);
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault, UseStringEnumConverter = true, WriteIndented = true)]
[JsonSerializable(typeof(CapabilitySchema))]
internal sealed partial class CapabilityJson : JsonSerializerContext;
