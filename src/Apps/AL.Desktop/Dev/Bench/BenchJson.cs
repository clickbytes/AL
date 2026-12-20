using System.Text.Json.Serialization;

namespace AL.Desktop;

// The file saved for one run: all terminals measured together.
internal sealed record BenchRunFile(int Version, BenchResult[] Results)
{
    internal const int CurrentVersion = 1;
}

// Source-generated, so saving and loading stay AOT-safe. Not-available metrics are NaN, hence the named literals.
[JsonSourceGenerationOptions(WriteIndented = true, UseStringEnumConverter = true,
    NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals)]
[JsonSerializable(typeof(BenchRunFile))]
internal sealed partial class BenchJson : JsonSerializerContext;
