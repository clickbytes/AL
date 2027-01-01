using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;

/// <summary>One word for each thing: no text of the desktop source says one that the vocabulary replaced.</summary>
internal static partial class VocabularyChecks
{
    [GeneratedRegex(@"\bworkspaces?\b|\bobserv(e|er|ing)\b|\bwriters?\b|\bdetach(ed|ing)?\b|\boverview\b|" +
        @"\badmission\b|\bdomains?\b|\bDIP\b|\bsnapshots?\b|synchroniz|resource manager|session manager|AL Home|" +
        @"\bnew tab\b|provider tab|Session ended|terminal session|live session",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Banned();

    [GeneratedRegex(@"\bRO\b", RegexOptions.CultureInvariant)]
    private static partial Regex BannedAsWritten();

    internal static void Run()
    {
        CheckLexer();
        CheckSource(Sources());
        Console.WriteLine("PASS the desktop texts use one word for each thing");
    }

    // The application, the shared UI and each desktop feature library.
    private static string[] Sources([CallerFilePath] string here = "")
    {
        var source = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, "..", "..", "..", "..", "src"));
        return [Path.Combine(source, "Apps", "AL.Desktop"),
            .. Directory.EnumerateDirectories(Path.Combine(source, "Desktop"), "AL.Desktop.*").Order()];
    }

    private static void CheckSource(string[] sources)
    {
        var allowed = VocabularyAllowList.Entries.Select(entry => (entry.File, entry.Literal)).ToHashSet();
        var used = new HashSet<(string, string)>();
        var found = new List<string>();
        foreach (var source in sources)
        {
            Require(Directory.Exists(source), "The desktop source is missing: " + source);
            foreach (var path in Directory.EnumerateFiles(source, "*.cs", SearchOption.AllDirectories))
            {
                var file = Path.GetRelativePath(source, path).Replace('\\', '/');
                if (file.Split('/')[0] is "Dev" or "Diagnostics" or "bin" or "obj") continue;
                foreach (var text in Literals(File.ReadAllText(path)))
                {
                    if (!Banned().IsMatch(text) && !BannedAsWritten().IsMatch(text)) continue;
                    if (allowed.Contains((file, text))) used.Add((file, text));
                    else found.Add($"{file}: {text}");
                }
            }
        }
        found.AddRange(allowed.Except(used).Select(entry => $"unused allow list entry: {entry.Item1}: {entry.Item2}"));
        Require(found.Count == 0, "Words that the vocabulary replaced:" + Environment.NewLine +
            string.Join(Environment.NewLine, found));
    }

    private static void CheckLexer()
    {
        const string code = """"
            // "comment"
            /* "comment" */
            var quote = '"';
            var plain = "a \"b\"\nc";
            var verbatim = @"d ""e"" \f";
            var holes = $"g {Name("h", '}')} {{i}}";
            var raw = """j "k" l""";
            """";
        string[] expected = ["a \"b\"\nc", "d \"e\" \\f", "g {} {i}", "h", "j \"k\" l"];
        var read = Literals(code).ToArray();
        Require(read.SequenceEqual(expected), "The lexer reads: " + string.Join(" | ", read));
    }

    /// <summary>The text of every string literal. A hole of an interpolated string reads as {}.</summary>
    private static List<string> Literals(string code)
    {
        var texts = new List<string>();
        Scan(code, 0, texts, inHole: false);
        return texts;
    }

    // Reads code to its end, or in a hole to the brace that closes it. Returns where it stopped.
    private static int Scan(string code, int at, List<string> texts, bool inHole)
    {
        var depth = 0;
        while (at < code.Length)
        {
            var next = at + 1 < code.Length ? code[at + 1] : '\0';
            if (code[at] == '/' && next == '/') at = After(code, "\n", at);
            else if (code[at] == '/' && next == '*') at = After(code, "*/", at + 2);
            else if (code[at] == '\'')
            {
                for (at++; at < code.Length && code[at] != '\''; at++)
                    if (code[at] == '\\') at++;
                at++;
            }
            else if (code[at] is '"' or '$' or '@') at = Literal(code, at, texts);
            else if (inHole && code[at] == '}' && depth == 0) return at;
            else
            {
                depth += code[at] == '{' ? 1 : code[at] == '}' ? -1 : 0;
                at++;
            }
        }
        return at;
    }

    private static int After(string code, string end, int from)
    {
        var found = code.IndexOf(end, from, StringComparison.Ordinal);
        return found < 0 ? code.Length : found + end.Length;
    }

    private static int Literal(string code, int at, List<string> texts)
    {
        var dollars = 0;
        var verbatim = false;
        for (; at < code.Length && code[at] is '$' or '@'; at++)
            if (code[at] == '$') dollars++;
            else verbatim = true;
        // A name such as @event.
        if (at >= code.Length || code[at] != '"') return at;
        var quotes = Count(code, at, '"');
        var raw = quotes >= 3;
        if (!raw) quotes = 1;
        var closing = new string('"', quotes);
        var opening = dollars == 0 ? null : new string('{', dollars);
        var text = new StringBuilder();
        var nested = new List<string>();
        for (at += quotes; at < code.Length;)
        {
            if (string.CompareOrdinal(code, at, closing, 0, quotes) == 0)
            {
                if (!verbatim || Count(code, at, '"') < 2) break;
                text.Append('"');
                at += 2;
            }
            else if (opening is not null && string.CompareOrdinal(code, at, opening, 0, dollars) == 0)
            {
                if (!raw && Count(code, at, '{') >= 2)
                {
                    text.Append('{');
                    at += 2;
                    continue;
                }
                at = Scan(code, at + dollars, nested, inHole: true) + dollars;
                text.Append("{}");
            }
            else if (!raw && opening is not null && code[at] == '}' && Count(code, at, '}') >= 2)
            {
                text.Append('}');
                at += 2;
            }
            else if (!raw && !verbatim && code[at] == '\\') at = Escape(code, at, text);
            else text.Append(code[at++]);
        }
        texts.Add(text.ToString());
        texts.AddRange(nested);
        return at + quotes;
    }

    private static int Escape(string code, int at, StringBuilder text)
    {
        var mark = code[at + 1];
        if (mark == 'u')
        {
            text.Append((char)Convert.ToInt32(code.Substring(at + 2, 4), 16));
            return at + 6;
        }
        text.Append(mark switch { 'n' => '\n', 'r' => '\r', 't' => '\t', '0' => '\0', 'e' => '\e', _ => mark });
        return at + 2;
    }

    private static int Count(string code, int at, char mark)
    {
        var end = at;
        while (end < code.Length && code[end] == mark) end++;
        return end - at;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
