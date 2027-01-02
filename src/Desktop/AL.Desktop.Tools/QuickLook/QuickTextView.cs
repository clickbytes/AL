using System.Text.RegularExpressions;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace AL.Desktop;

/// <summary>Lightweight, inert formatting. Markdown links and HTML remain text.</summary>
internal static partial class QuickTextView
{
    internal static SelectableTextBlock Create(QuickText document, TerminalTheme theme, bool sidePreview = false)
    {
        var mono = new FontFamily("Consolas");
        var text = new SelectableTextBlock
        {
            Name = "QuickLookText", TextWrapping = document.Kind == QuickTextKind.Code ? TextWrapping.NoWrap : TextWrapping.Wrap,
            Foreground = Brush.Parse(theme.Text)
        };
        if (document.Kind != QuickTextKind.Markdown) text.FontFamily = mono;
        if (document.Kind == QuickTextKind.Plain)
        {
            text.Text = document.Text;
            return text;
        }

        var accent = Brush.Parse(theme.Accent);
        var comment = Brush.Parse(theme.Muted);
        var quietCode = sidePreview && document.Kind == QuickTextKind.Code;
        if (quietCode)
        {
            text.FontSize = 13;
            text.LineHeight = 19;
        }
        var literal = quietCode ? text.Foreground : Brush.Parse(theme.Roles.TabCpuMedium);
        var number = quietCode ? accent : Brush.Parse(theme.Roles.TabCpuHigh);
        var runs = text.Inlines!;
        try
        {
            if (document.Kind == QuickTextKind.Markdown) Markdown();
            else Code(document.Text);
        }
        catch (RegexMatchTimeoutException) { text.Text = document.Text; }
        return text;

        void Code(string source)
        {
            int from = 0;
            foreach (Match match in Tokens().Matches(source))
            {
                if (runs.Count >= 1000) break;
                if (match.Index > from) runs.Add(new Run(source[from..match.Index]));
                var color = match.Value[0] switch
                {
                    '"' or '\'' or '\u0060' => literal,
                    '#' or '/' or '-' => comment,
                    >= '0' and <= '9' => number,
                    _ => accent
                };
                runs.Add(new Run(match.Value) { Foreground = color });
                from = match.Index + match.Length;
            }
            if (from < source.Length) runs.Add(new Run(source[from..]));
        }

        void Markdown()
        {
            bool fenced = false;
            using var reader = new StringReader(document.Text);
            while (reader.ReadLine() is { } line)
            {
                if (runs.Count >= 1000) { runs.Add(new Run(line + "\n" + reader.ReadToEnd())); break; }
                if (line.StartsWith("\u0060\u0060\u0060", StringComparison.Ordinal))
                {
                    fenced = !fenced;
                    runs.Add(new Run("\n"));
                    continue;
                }
                if (fenced)
                {
                    runs.Add(new Run(line + "\n") { FontFamily = mono, Foreground = accent });
                    continue;
                }
                int level = 0;
                while (level < line.Length && line[level] == '#') level++;
                if (level is >= 1 and <= 6 && level < line.Length && line[level] == ' ')
                {
                    runs.Add(new Run(line[(level + 1)..] + "\n") { FontSize = Math.Max(15, 25 - 2 * level),
                        FontWeight = FontWeight.Bold, Foreground = accent });
                    continue;
                }
                if (line.StartsWith("> ", StringComparison.Ordinal))
                {
                    runs.Add(new Run("│  " + line[2..] + "\n") { Foreground = comment, FontStyle = FontStyle.Italic });
                    continue;
                }
                if (line.StartsWith("- ", StringComparison.Ordinal) || line.StartsWith("* ", StringComparison.Ordinal))
                    line = "  •  " + line[2..];
                int from = 0;
                foreach (Match match in InlineMarks().Matches(line))
                {
                    if (runs.Count >= 1000) break;
                    if (match.Index > from) runs.Add(new Run(line[from..match.Index]));
                    runs.Add(match.Value[0] == '*' ? new Run(match.Value[2..^2]) { FontWeight = FontWeight.Bold } :
                        new Run(match.Value[1..^1]) { FontFamily = mono, Foreground = accent });
                    from = match.Index + match.Length;
                }
                runs.Add(new Run(line[from..] + "\n"));
            }
        }
    }

    [GeneratedRegex("""//[^\r\n]*|#[^\r\n]*|--[^\r\n]*|"(?:\\.|[^"\\\r\n])*"|'(?:\\.|[^'\\\r\n])*'|\b\d+(?:\.\d+)?\b|\b(?:async|await|break|case|catch|class|const|continue|def|else|enum|export|false|for|foreach|from|function|if|import|in|int|internal|interface|let|namespace|new|null|private|public|record|return|static|string|struct|switch|throw|true|try|using|var|void|while|select|where|order|by|join)\b""",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, 100)]
    private static partial Regex Tokens();

    [GeneratedRegex(@"\*\*[^*]+\*\*|\u0060[^\u0060]+\u0060", RegexOptions.CultureInvariant, 100)]
    private static partial Regex InlineMarks();
}
