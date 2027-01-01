using AL.Session.Contracts;
using AL.Terminal;
using static TerminalHelpers;

internal static class ShellPreferenceChecks
{
    internal static void Run()
    {
        var provider = new WindowsTerminalProvider();
        var available = provider.Available();
        var plain = available.Where(name => KnownShells.Find(name) is not null).ToArray();
        Check(plain.Length > 0 && available.Take(plain.Length).SequenceEqual(
            KnownShells.BuiltIn.Select(shell => shell.Id).Where(plain.Contains)),
            "host advertises installed shells in default preference order");
        Check(KnownShells.BuiltIn.All(shell => provider.Supports(shell.Id)) && !provider.Supports("powershell.exe") &&
            !provider.Supports(@"C:\Windows\System32\cmd.exe"), "exact shell allowlist");
        Console.WriteLine($"PASS shell preferences ({string.Join(", ", available)}) and explicit allowlist");
    }
}
