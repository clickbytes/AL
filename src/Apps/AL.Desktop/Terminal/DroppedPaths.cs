using System.Text;
using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>What a drop types, or why it types nothing.</summary>
internal readonly record struct DroppedText(string? Text, string? Refusal);

/// <summary>Writes the paths of dropped files the way the shell of a terminal reads them.</summary>
internal static class DroppedPaths
{
    internal const string Ssh = "Files on this computer cannot be opened in an SSH terminal.";
    internal const string NoWslForm = "This path has no form in WSL.";
    internal const string ControlCharacter = "A name with a line break or control character cannot be dropped.";
    internal const string NoPath = "Only files and folders on this computer can be dropped.";
    internal const string Substitution = "A name with $, ` or ! cannot be dropped here.";
    internal const string CurlyQuotes = "A name with curly double quotes cannot be dropped here.";

    // Without quotes, a shell reads one of these as more than a part of a name.
    private const string NeedsQuotes = " &()[]{}<>^|;,=%!'`~$";
    // PowerShell ends a double-quoted string at any of these.
    private const string PowerShellDoubleQuotes = "\u201C\u201D\u201E";
    // PowerShell ends a single-quoted string at any of these.
    private const string PowerShellQuotes = "'\u2018\u2019\u201A\u201B";

    /// <param name="shell">The shell of the terminal. Anything else, such as an agent, gets the Windows form.</param>
    /// <param name="paths">Full Windows paths in drop order. An empty one stands for an item without a path.</param>
    internal static DroppedText For(string shell, IReadOnlyList<string> paths)
    {
        if (shell == "ssh") return new(null, Ssh);
        List<string> written = [];
        foreach (var dropped in paths)
        {
            if (dropped.Length == 0) return new(null, NoPath);
            if (dropped.Any(Disguises)) return new(null, ControlCharacter);
            // A folder can arrive with a closing separator, which would escape the closing quote.
            var path = Path.TrimEndingDirectorySeparator(dropped);
            switch (shell)
            {
                case "pwsh" or "powershell":
                    written.Add(PowerShell(path));
                    break;
                case "git-bash":
                    written.Add(Posix(path.Replace('\\', '/')));
                    break;
                case "wsl":
                    if (path is not [var drive, ':', '\\', ..] || !char.IsAsciiLetter(drive)) return new(null, NoWslForm);
                    written.Add(Posix($"/mnt/{char.ToLowerInvariant(drive)}/{path[3..].Replace('\\', '/')}"));
                    break;
                case "cmd":
                    written.Add(Windows(path));
                    break;
                // The program behind any other terminal can be a shell that runs what stands in double quotes.
                default:
                    if (path.AsSpan().IndexOfAny('$', '`', '!') >= 0) return new(null, Substitution);
                    if (path.AsSpan().IndexOfAny(PowerShellDoubleQuotes) >= 0) return new(null, CurlyQuotes);
                    written.Add(Windows(path));
                    break;
            }
        }
        return new(string.Join(' ', written), null);
    }

    // A line break, a control character or a change of direction: the typed line would not look like what it is.
    private static bool Disguises(char c) => char.IsControl(c) || c is '\u2028' or '\u2029' or '\u061C' or
        '\u200E' or '\u200F' or >= '\u202A' and <= '\u202E' or >= '\u2066' and <= '\u2069';

    private static string Windows(string path) => path.AsSpan().IndexOfAny(NeedsQuotes) < 0 ? path : $"\"{path}\"";

    private static string PowerShell(string path)
    {
        var quoted = new StringBuilder("'");
        foreach (var c in path)
        {
            quoted.Append(c);
            if (PowerShellQuotes.Contains(c)) quoted.Append(c);
        }
        return quoted.Append('\'').ToString();
    }

    private static string Posix(string path) => $"'{path.Replace("'", "'\\''")}'";
}
