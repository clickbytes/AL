using System.Globalization;
using System.Text;

namespace AL.Terminal;

/// <summary>
/// Which answers of the engine are true for AL. The engine also claims images that AL does not draw, colours that are
/// not those of the theme, and repeats titles, which would type text that any output chose into the program. A query
/// without an answer is normal for programs.
/// </summary>
internal static class AnswerPolicy
{
    // Disambiguated keys. The other levels of the kitty keyboard protocol need key events that AL does not send.
    internal const int KeyboardFlags = 1;
    private const string Status = "\e]7501;";
    private const string Images = "4";
    // Cursor keys, wrapping, cursor, mouse, alternate screen, bracketed paste, synchronized output, Windows keys.
    private static readonly string[] Modes =
        ["1", "7", "25", "47", "1000", "1002", "1003", "1006", "1047", "1049", "2004", "2026", "9001"];

    internal static byte[]? Filter(byte[] answer)
    {
        var text = Encoding.ASCII.GetString(answer);
        if (text.StartsWith(Status, StringComparison.Ordinal)) return answer;
        if (!text.StartsWith("\e[", StringComparison.Ordinal) || text.Length < 4) return null;
        var body = text[2..^1];
        return text[^1] switch
        {
            'c' when body[0] == '?' => Bytes($"\e[?{string.Join(';', body[1..].Split(';').Where(part => part != Images))}c"),
            'u' when body[0] == '?' && int.TryParse(body[1..], NumberStyles.None, CultureInfo.InvariantCulture, out var flags) =>
                Bytes($"\e[?{flags & KeyboardFlags}u"),
            // A program relies on a mode that is reported as known, for example on reports of focus or size.
            'y' when body[0] == '?' && !Modes.Contains(body[1..].Split(';')[0]) =>
                Bytes($"\e[?{body[1..].Split(';')[0]};0$y"),
            'c' or 'n' or 'R' or 'y' => answer,
            // The size in cells. The sizes in pixels belong to another screen.
            't' when body.StartsWith("8;", StringComparison.Ordinal) => answer,
            _ => null
        };
    }

    private static byte[] Bytes(string text) => Encoding.ASCII.GetBytes(text);
}
