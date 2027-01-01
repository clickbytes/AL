namespace AL.Desktop;

/// <summary>A location as printed, without the diagnostic suffix. No file access is implied.</summary>
internal sealed record TerminalLocation(string Path, int? Line = null, int? Column = null)
{
    internal string Display => Line is null ? Path : Column is null ? $"{Path}:{Line}" : $"{Path}:{Line}:{Column}";
}

internal sealed record LocationHit(CellSelection Cells, LinkHit? Link, TerminalLocation? Location);
