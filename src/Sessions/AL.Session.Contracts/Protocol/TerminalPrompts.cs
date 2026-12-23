namespace AL.Session.Contracts;

/// <summary>
/// Where the programs of a terminal say their prompts are, and the folder they report. Any program can forge both,
/// so they are only hints.
/// </summary>
/// <param name="Offset">The output offset that the rows belong to.</param>
/// <param name="History">The history rows at that offset. Row <c>History</c> is the first row of the screen.</param>
/// <param name="Rows">Ascending rows of the prompts, counted from the oldest kept history row.</param>
public sealed record TerminalPrompts(long Offset, int History, int[] Rows, string? Folder, bool Alternate)
{
    public const int Limit = 1000;
    public const int FolderLimit = 4096;
    public static TerminalPrompts None { get; } = new(0, 0, [], null, false);
}
