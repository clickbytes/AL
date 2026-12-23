namespace AL.Desktop;

/// <summary>A paste cut into writes that the host accepts, with one bracket around all of them.</summary>
internal sealed class PasteParts
{
    internal const int Limit = 1024 * 1024;
    /// <summary>Half of what the host accepts in one write, for progress and for a program that reads slowly.</summary>
    internal const int Size = 8192;
    private const string Start = "\e[200~";
    private const string End = "\e[201~";
    private readonly bool bracketed;

    internal IReadOnlyList<string> Parts { get; }

    /// <param name="clean">Text from TerminalInput.CleanPaste, which removes the end marker among other controls.</param>
    internal PasteParts(string clean, bool bracketed, int size = Size)
    {
        if (clean.Length > Limit) throw new InvalidOperationException("Paste exceeds the 1 MiB character limit.");
        this.bracketed = bracketed;
        var text = bracketed ? clean : clean.Replace('\n', '\r');
        List<string> parts = [];
        // The markers are added to the first and the last part, so both still fit into one write.
        var room = size - (bracketed ? Start.Length + End.Length : 0);
        for (int from = 0, end; from < text.Length; from = end)
        {
            end = Cut(text, from, Math.Min(text.Length, from + room));
            parts.Add(text[from..end]);
        }
        if (bracketed && parts.Count > 0)
        {
            parts[0] = Start + parts[0];
            parts[^1] += End;
        }
        Parts = parts;
    }

    /// <summary>What still has to be written when a paste stops early, so that the program leaves paste mode.</summary>
    /// <param name="delivered">Parts whose write succeeded.</param>
    /// <param name="failed">The next write failed, so its start may have arrived.</param>
    internal string? Closing(int delivered, bool failed) =>
        bracketed && delivered < Parts.Count && (delivered > 0 || failed) ? End : null;

    private static int Cut(string text, int from, int end)
    {
        if (end == text.Length) return end;
        var cut = end;
        var escape = text.LastIndexOf('\e', cut - 1, Math.Min(32, cut - from));
        if (escape > from && !Complete(text.AsSpan(escape, cut - escape))) cut = escape;
        if (cut - 1 > from && (char.IsHighSurrogate(text[cut - 1]) || text[cut - 1] == '\r' && text[cut] == '\n'))
            cut--;
        return cut;
    }

    private static bool Complete(ReadOnlySpan<char> sequence) =>
        sequence.Length > 1 && (sequence[1] != '[' ||
            sequence.Length > 2 && sequence[2..].IndexOfAnyInRange('@', '~') >= 0);
}
