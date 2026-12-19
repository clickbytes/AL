using Modules;

namespace AL.Contracts;

[Operation("grid.count", 1, "Count addressable cells in a terminal grid", Errors = ["invalid_grid"])]
public sealed record CountCells(int Columns, int Rows) : IQuery<int>;

[Operation("grid.measured", 1, "A terminal grid was measured")]
public sealed record GridMeasured(int Cells) : IEvent;
