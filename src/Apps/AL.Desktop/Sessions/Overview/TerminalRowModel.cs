namespace AL.Desktop;

/// <summary>Where the pane of a terminal is.</summary>
/// <param name="PaneName">The name that a person gave the pane.</param>
internal sealed record TerminalPlace(string Session, int Screen, string? PaneName);

/// <summary>What a row of All terminals says.</summary>
/// <param name="State">"Ended" or "Read-only". Null for a terminal that runs and takes input.</param>
internal sealed record TerminalRowModel(string Title, string? Folder, string? Place, string? Duration, string? State)
{
    internal string Line => string.Join(" · ",
        new[] { State, Folder, Place, Duration }.Where(part => !string.IsNullOrEmpty(part)));
}
