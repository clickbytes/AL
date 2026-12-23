using System.Text.Json.Serialization;

namespace AL.Agents;

internal sealed record AgentProfileDocument(int Version, IReadOnlyList<AgentProfileEntry> Profiles)
{
    internal const int CurrentVersion = 1;
}

internal sealed record AgentProfileEntry(Guid Id, string Name, string AdapterId, AgentAccountEntry Account);

internal sealed record AgentAccountEntry(string Kind, string Directory)
{
    internal const string ConfigDirectoryKind = "configDirectory";
}

// Unknown members are refused so that saving can never drop them.
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(AgentProfileDocument))]
internal sealed partial class AgentProfileJson : JsonSerializerContext;
