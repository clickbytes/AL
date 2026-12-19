using System.Text.Json.Serialization;

namespace AL.Contracts;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow)]
[JsonSerializable(typeof(CountCells))]
[JsonSerializable(typeof(GridMeasured))]
public partial class TerminalJson : JsonSerializerContext;
