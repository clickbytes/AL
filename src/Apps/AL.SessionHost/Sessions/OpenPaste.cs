namespace AL.SessionHost;

/// <summary>
/// Follows the bracket of a paste that a window writes in parts. When the window goes away in between, the host has
/// to close it, or the program takes everything after it as pasted text.
/// </summary>
internal sealed class OpenPaste
{
    internal const string Start = "\e[200~";
    internal const string End = "\e[201~";

    internal bool Active { get; private set; }

    /// <param name="text">One write. A window never cuts a marker in two.</param>
    internal void Follow(string text)
    {
        var start = text.LastIndexOf(Start, StringComparison.Ordinal);
        var end = text.LastIndexOf(End, StringComparison.Ordinal);
        if (start != end) Active = start > end;
    }
}
