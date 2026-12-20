namespace AL.Desktop;

// The commands typed into the shell, using only built-ins. Pure, so the quoting is testable.
internal static class BenchShellCommands
{
    internal const string Enter = "\r";
    internal const string Cancel = "\u0003";

    internal static bool Supports(DevShell shell) => shell is DevShell.PowerShell or DevShell.Cmd;

    internal static string PrintFile(DevShell shell, string path) => shell == DevShell.PowerShell
        ? $"Get-Content -LiteralPath '{path.Replace("'", "''")}'{Enter}"
        : $"type \"{path}\"{Enter}";

    // Prints prefix + suffix. The typed line never contains that text as one piece, so the echoed command
    // cannot be mistaken for the output: PowerShell joins two literals, cmd escapes the first suffix character.
    internal static string Echo(DevShell shell, string prefix, string suffix) => shell == DevShell.PowerShell
        ? $"echo ('{prefix}'+'{suffix}'){Enter}"
        : $"echo {prefix}^{suffix}{Enter}";
}
