using System.Text;

namespace AL.Desktop;

// The text typed into a terminal to start the helper. No -Wait: the shell stays usable and the run is
// stopped through its marker file. Null when the shell cannot take the command safely.
internal static class StressCommandLine
{
    internal static string? Build(DevShell shell, string exePath, StressSpec spec)
    {
        if (exePath.Length == 0 || exePath.Any(char.IsControl)) return null;
        var arguments = StressArguments.Serialize(spec);
        switch (shell)
        {
            case DevShell.PowerShell:
                var list = string.Join(",", arguments.Select(argument => "'" + PowerShellQuote(argument) + "'"));
                return $"Start-Process -FilePath '{PowerShellQuote(exePath)}' -ArgumentList {list} -WindowStyle Hidden\r";
            case DevShell.Cmd:
                // Inside quotes only '"' and '%' (variable expansion) are unsafe; neither belongs in a real path.
                if (exePath.Contains('"') || exePath.Contains('%')) return null;
                return $"start \"\" /b \"{exePath}\" {string.Join(' ', arguments)}\r";
            default:
                return null;
        }
    }

    // Single-quoted PowerShell strings: ' is doubled, and so are the typographic quotes PowerShell also treats as quotes.
    private static string PowerShellQuote(string text)
    {
        var quoted = new StringBuilder(text.Length + 2);
        foreach (var c in text)
        {
            quoted.Append(c);
            if (c is '\'' or '\u2018' or '\u2019' or '\u201A' or '\u201B') quoted.Append(c);
        }
        return quoted.ToString();
    }
}
