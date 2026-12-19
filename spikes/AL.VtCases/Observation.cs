using System.Text.Json.Serialization;

namespace AL.VtCases;

internal sealed record Slot(string? Text, int Width, bool Continuation);
internal sealed record Observation(string Case, bool Split, int Step, int Cols, int Rows, int X, int Y, Slot[] Cells);

[JsonSerializable(typeof(Observation))]
internal partial class SnapshotJson : JsonSerializerContext;
