namespace AL.Terminal;

internal static class ShellCatalog
{
    // The host advertises the available shells in default preference order.
    private static readonly string[] Known = ["pwsh", "powershell", "cmd"];

    internal static bool Supports(string shell) => Known.Contains(shell);
    internal static string[] Available() =>
        Known.Where(shell => File.Exists(Find(shell).Executable)).ToArray();

    internal static (string Executable, string Arguments) Resolve(string shell)
    {
        var entry = Find(shell);
        if (!File.Exists(entry.Executable)) throw new FileNotFoundException("Shell unavailable");
        return entry;
    }

    private static (string Executable, string Arguments) Find(string shell)
    {
        const string noProfile = "-NoLogo -NoProfile";
        string system = Environment.SystemDirectory;
        string programs = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        return shell switch
        {
            "powershell" => (Path.Combine(system, @"WindowsPowerShell\v1.0\powershell.exe"), noProfile),
            "cmd" => (Path.Combine(system, "cmd.exe"), "/d /q"),
            "pwsh" when Path.IsPathFullyQualified(programs) =>
                (Path.Combine(programs, @"PowerShell\7\pwsh.exe"), noProfile),
            "pwsh" => (string.Empty, noProfile),
            _ => throw new ArgumentException("Unsupported shell", nameof(shell))
        };
    }
}
