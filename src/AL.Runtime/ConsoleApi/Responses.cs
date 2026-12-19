using AL.Runtime.Composition;
using System.Text.Json.Serialization;

namespace AL.Runtime.ConsoleApi;

internal sealed record Measured(int Cells, int Displayed);
internal sealed record Failure(string Error);
internal sealed record RuntimeStatus(int Protocol, bool Reflection, int Capacity, ModuleStatus[] Modules);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(Measured))]
[JsonSerializable(typeof(RuntimeStatus))]
[JsonSerializable(typeof(Failure))]
internal partial class ResponseJson : JsonSerializerContext;
