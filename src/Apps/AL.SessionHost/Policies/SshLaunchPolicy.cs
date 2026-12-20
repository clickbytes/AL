namespace AL.SessionHost;

internal static class SshLaunchPolicy
{
    internal static string? FindExecutable()
    {
        if (!OperatingSystem.IsWindows()) return null;
        var candidate = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            "System32", "OpenSSH", "ssh.exe");
        return File.Exists(candidate) ? candidate : null;
    }
}
