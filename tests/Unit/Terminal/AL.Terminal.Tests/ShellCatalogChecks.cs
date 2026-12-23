using AL.Session.Contracts;
using AL.Terminal;

/// <summary>Which shells are offered and how they start, with injected locations.</summary>
internal static class ShellCatalogChecks
{
    private const string System32 = @"C:\fixture\System32";
    private const string Programs = @"C:\fixture\Programs";
    private const string Registered = @"C:\fixture\RegisteredGit";

    private static readonly string Pwsh = Path.Combine(Programs, @"PowerShell\7\pwsh.exe");
    private static readonly string PowerShell = Path.Combine(System32, @"WindowsPowerShell\v1.0\powershell.exe");
    private static readonly string Cmd = Path.Combine(System32, "cmd.exe");
    private static readonly string Bash = Path.Combine(Programs, @"Git\bin\bash.exe");
    private static readonly string Wsl = Path.Combine(System32, "wsl.exe");

    internal static void Run()
    {
        CheckList();
        CheckArguments();
        CheckGitLocation();
        CheckRefusals();
        Console.WriteLine("PASS shell catalog: order, user profile variants, exact arguments, locations and refusals");
    }

    private static void CheckList()
    {
        var everything = new ShellCatalog(new Locations(Pwsh, PowerShell, Cmd, Bash, Wsl) { HasWslDistribution = true });
        Check(everything.Available().SequenceEqual(["pwsh", "powershell", "cmd", "git-bash", "wsl",
            "pwsh+profile", "powershell+profile", "cmd+profile", "git-bash+profile"]), "all shells in preference order");

        var system = new ShellCatalog(new Locations(PowerShell, Cmd, Wsl));
        Check(system.Available().SequenceEqual(["powershell", "cmd", "powershell+profile", "cmd+profile"]),
            "only installed shells, and no WSL without a distribution");

        var relative = new ShellCatalog(new Locations(Pwsh, Bash, Cmd) { ProgramFiles = "" });
        Check(relative.Available().SequenceEqual(["cmd", "cmd+profile"]), "no location relative to the current folder");
    }

    private static void CheckArguments()
    {
        var catalog = new ShellCatalog(new Locations(Pwsh, PowerShell, Cmd, Bash, Wsl) { HasWslDistribution = true });
        foreach (var (requested, executable, arguments) in new[]
        {
            ("pwsh", Pwsh, "-NoLogo -NoProfile"), ("pwsh+profile", Pwsh, "-NoLogo"),
            ("powershell", PowerShell, "-NoLogo -NoProfile"), ("powershell+profile", PowerShell, "-NoLogo"),
            ("cmd", Cmd, "/d /q"), ("cmd+profile", Cmd, "/q"),
            ("git-bash", Bash, "--noprofile --norc -i"), ("git-bash+profile", Bash, "--login -i"),
            ("wsl", Wsl, "")
        })
            Check(catalog.Supports(requested) && catalog.Resolve(requested) == (executable, arguments), requested);
    }

    private static void CheckGitLocation()
    {
        var registered = Path.Combine(Registered, @"bin\bash.exe");
        Check(Resolve(new Locations(registered) { GitInstallPath = Registered }) == registered, "registered installation");
        Check(Resolve(new Locations(Bash, registered) { GitInstallPath = Registered }) == Bash, "Program Files first");
        foreach (var path in (string[])["Git", @"\Git", "C:Git", @"\\server\share\Git", @"C:\fixture\Git:stream"])
            Check(!new ShellCatalog(new Locations(Path.Combine(path, @"bin\bash.exe")) { GitInstallPath = path })
                .Available().Contains("git-bash"), $"refused installation path {path}");

        static string Resolve(Locations locations) => new ShellCatalog(locations).Resolve("git-bash").Executable;
    }

    private static void CheckRefusals()
    {
        var catalog = new ShellCatalog(new Locations(Pwsh, PowerShell, Cmd, Bash, Wsl) { HasWslDistribution = true });
        foreach (var requested in (string[])["", "+profile", "bash", "CMD", "cmd.exe", Cmd, KnownShells.Custom,
            KnownShells.WithProfile(KnownShells.Custom), "wsl+profile", "cmd+profile+profile"])
        {
            Check(!catalog.Supports(requested), $"unsupported '{requested}'");
            Throws<ArgumentException>(() => catalog.Resolve(requested));
        }
        Throws<FileNotFoundException>(() => new ShellCatalog(new Locations()).Resolve("cmd"));
    }

    private static void Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }

    private sealed class Locations(params string[] files) : IShellLocations
    {
        public string SystemDirectory => System32;
        public string ProgramFiles { get; init; } = Programs;
        public string? GitInstallPath { get; init; }
        public bool HasWslDistribution { get; init; }
        public bool FileExists(string path) => files.Contains(path, StringComparer.OrdinalIgnoreCase);
    }
}
