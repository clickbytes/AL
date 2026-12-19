using System.Text.Json.Serialization;
using Modules;

namespace AL.AotProbe;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record CountCells(int Columns, int Rows) : IQuery<int>;
internal sealed record GridMeasured(int Cells) : IEvent;

[JsonSerializable(typeof(CountCells))]
[JsonSerializable(typeof(GridMeasured))]
internal partial class ProbeJson : JsonSerializerContext;
