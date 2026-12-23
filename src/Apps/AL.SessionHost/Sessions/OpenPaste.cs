namespace AL.SessionHost;

/// <summary>
/// Follows the bracket of a paste that a window writes in parts. When the window goes away in between, the host has
/// to close it, or the program takes everything after it as pasted text. A window never cuts a marker in two.
/// </summary>
internal sealed class OpenPaste
{
    private const string Start = "\e[200~";
    internal const string End = "\e[201~";

    internal bool Active { get; private set; }

    /// <summary>The end could not be written when the window went away, so it goes before the next input.</summary>
    internal bool Owed { get; private set; }

    /// <summary>A write that fails may still have opened a paste.</summary>
    internal void Writing(string text) => Active |= text.Contains(Start, StringComparison.Ordinal);

    internal void Written(string text)
    {
        var end = text.LastIndexOf(End, StringComparison.Ordinal);
        if (end >= 0) Active = text.LastIndexOf(Start, StringComparison.Ordinal) > end;
        Owed &= Active;
    }

    internal void Owe() => Owed = true;
}
