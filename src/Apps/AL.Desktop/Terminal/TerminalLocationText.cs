using System.Globalization;
using System.Text;

namespace AL.Desktop;

internal readonly record struct LocationMatch(int Start, int Length, TerminalLocation Location);

/// <summary>Lexical hints in one logical line. Offsets refer to its original UTF-16 text. No disk access.</summary>
internal static class TerminalLocationText
{
    internal static IEnumerable<LocationMatch> Find(string text)
    {
        for (var cursor = 0; cursor < text.Length;)
        {
            var first = text[cursor];
            if (Boundary(first) || first is '(' or '[' or ')' or ']' or ',' or ';')
            {
                cursor++;
                continue;
            }
            if (text.AsSpan(cursor).StartsWith("path=", StringComparison.OrdinalIgnoreCase))
            {
                cursor += "path=".Length;
                continue;
            }

            var quote = first is '"' or '\'' or '\u0060' ? first : '\0';
            var start = cursor;
            var close = -1;
            if (quote != '\0')
            {
                start++;
                close = text.IndexOf(quote, start);
                if (close < 0)
                {
                    while (cursor < text.Length && !Boundary(text[cursor])) cursor++;
                    continue;
                }
                cursor = close + 1;
            }
            var end = End(text, ref cursor, close < 0);
            // "a file.cs":10:3 and "a file.cs:10:3" both name the same location.
            if (close >= 0 && end == close + 1) end = close;
            if (end - start is <= 0 or > 4128) continue;
            if (StackFrame(text, start, end, quote, close, out var diagnostic))
            {
                cursor = diagnostic.Start + diagnostic.Length;
                yield return diagnostic;
                continue;
            }
            if (Parse(text.AsSpan(start, end - start), quote) is { } location)
                yield return new(start, end - start, location);
        }
    }

    // .NET prints "in source.cs:line 8" and Python prints 'File "source.py", line 8'.
    private static bool StackFrame(string text, int start, int end, char quote, int close, out LocationMatch match)
    {
        match = default;
        int pathEnd, digits;
        if (text.AsSpan(start, end - start).EndsWith(":line", StringComparison.OrdinalIgnoreCase) &&
            end < text.Length && text[end] == ' ')
        {
            pathEnd = end - 5;
            digits = end + 1;
        }
        else if (close >= 0 && text.AsSpan(close + 1).StartsWith(", line ", StringComparison.Ordinal))
        {
            pathEnd = close;
            digits = close + 8;
        }
        else return false;
        var after = digits;
        while (after < text.Length && char.IsAsciiDigit(text[after])) after++;
        if (after < text.Length && !Boundary(text[after]) && text[after] is not (',' or '.' or ')' or ':')) return false;
        if (!Positive(text.AsSpan(digits, after - digits), out var line) ||
            Parse(text.AsSpan(start, pathEnd - start), quote) is not { Line: null } path ||
            path.Path.StartsWith("http://", StringComparison.Ordinal)) return false;
        match = new(start, after - start, path with { Line = line });
        return true;
    }

    private static bool Boundary(char value) =>
        char.IsWhiteSpace(value) || value is '<' or '>' or '|' or '{' or '}' or >= '\u2500' and <= '\u259F';

    private static int End(string text, ref int cursor, bool unquoted)
    {
        var start = cursor;
        int end = start, round = 0, square = 0;
        for (; end < text.Length; end++)
        {
            var c = text[end];
            if (c == ' ' && round == 1 && end > start && text[end - 1] == ',' &&
                end + 1 < text.Length && char.IsAsciiDigit(text[end + 1])) continue;
            if (Boundary(c) || c is '"' or '\u0060') break;
            // Commas belong to folder names, diagnostic coordinates and URL queries.
            if (unquoted && c == ',' && round == 0 && end - start is > 0 and <= 255 &&
                BareFile(text.AsSpan(start, end - start))) break;
            if (c == '(') round++;
            else if (c == '[') square++;
            else if (c == ')' && --round < 0 || c == ']' && --square < 0) break;
        }
        cursor = end;
        while (end > start && text[end - 1] is '.' or ',' or ';' or ':' or '!' or '?' or '\'') end--;
        return end;
    }

    private static TerminalLocation? Parse(ReadOnlySpan<char> text, char quote)
    {
        if (text.StartsWith("localhost:", StringComparison.OrdinalIgnoreCase))
        {
            var port = text["localhost:".Length..];
            var end = port.IndexOfAny('/', '?', '#');
            if (end >= 0) port = port[..end];
            if (port.Length > 5 || !Positive(port, out var number) || number > 65535) return null;
            var link = LinkPolicy.Check("http://" + text.ToString());
            return link is null ? null : new(link.Target);
        }

        int? line = null, column = null;
        var drive = text.Length >= 3 && char.IsAsciiLetter(text[0]) && text[1] == ':' && Slash(text[2]);
        var colon = text[(drive ? 3 : 0)..].IndexOf(':');
        var open = text.LastIndexOf('(');
        if (colon >= 0)
        {
            var index = colon + (drive ? 3 : 0);
            if (!Numbers(text[(index + 1)..], ':', out line, out column)) return null;
            text = text[..index];
        }
        else if (open >= 0 && open + 1 < text.Length && text[^1] == ')' && char.IsAsciiDigit(text[open + 1]) &&
            text[open..].IndexOfAny('/', '\\') < 0)
        {
            if (!Numbers(text[(open + 1)..^1], ',', out line, out column)) return null;
            text = text[..open];
        }
        if (quote != '\0' && !text.IsEmpty && text[^1] == quote) text = text[..^1];
        if (!ValidPath(text, drive, line.HasValue)) return null;
        return new(text.ToString(), line, column);
    }

    private static bool Numbers(ReadOnlySpan<char> suffix, char separator, out int? line, out int? column)
    {
        line = column = null;
        var split = suffix.IndexOf(separator);
        if (split >= 0)
        {
            if (!Positive(suffix[(split + 1)..].TrimStart(), out var second)) return false;
            column = second;
            suffix = suffix[..split];
        }
        if (!Positive(suffix, out var first)) return false;
        line = first;
        return true;
    }

    private static bool Positive(ReadOnlySpan<char> digits, out int value) =>
        int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value > 0;

    private static bool Slash(char c) => c is '/' or '\\';

    private static bool ValidPath(ReadOnlySpan<char> path, bool drive, bool diagnostic)
    {
        if (path.Length is 0 or > 4096 || Slash(path[0]) || path[0] is '~' or '%' or '$' or '-' ||
            path.Length != path.Trim().Length || path.IndexOfAny("\"<>|?*") >= 0) return false;
        foreach (var rune in path.EnumerateRunes())
            if (Rune.GetUnicodeCategory(rune) is UnicodeCategory.Control or UnicodeCategory.Format or
                UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator) return false;

        var rest = drive ? path[3..] : path;
        if (!rest.IsEmpty && Slash(rest[0]) || rest.Contains("//", StringComparison.Ordinal) ||
            rest.Contains(@"\\", StringComparison.Ordinal) || rest.Contains('=')) return false;
        var leaf = Path.GetFileNameWithoutExtension(path);
        if (leaf.Length is 3 or 4 && leaf.ToString().ToUpperInvariant() is "CON" or "NUL" or "AUX" or "PRN" or
            ['C', 'O', 'M', >= '1' and <= '9'] or ['L', 'P', 'T', >= '1' and <= '9']) return false;
        if (drive || path.StartsWith(@".\") || path.StartsWith("./") || path.StartsWith(@"..\") ||
            path.StartsWith("../") || Slash(path[^1]) || path.Contains('\\')) return true;

        // A bare dotted word can equally well be a host, a version, or a method name.
        if (diagnostic || path.Contains('/')) return !Path.GetExtension(path).IsEmpty;
        return BareFile(path);
    }

    private static bool BareFile(ReadOnlySpan<char> path) =>
        path.IndexOfAny('/', '\\', ':') < 0 && Path.GetExtension(path).ToString().ToLowerInvariant() is
            ".cs" or ".csproj" or ".sln" or ".fs" or ".vb" or ".c" or ".h" or ".cpp" or ".hpp" or ".rs" or
            ".go" or ".py" or ".rb" or ".java" or ".kt" or ".js" or ".jsx" or ".ts" or ".tsx" or ".php" or
            ".css" or ".html" or ".sql" or ".ps1" or ".sh" or ".bat" or ".cmd" or ".md" or ".txt" or ".log" or
            ".json" or ".xml" or ".yaml" or ".yml" or ".toml" or ".ini" or ".csv" or ".xaml" or ".axaml";
}
