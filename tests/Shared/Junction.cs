using System.Diagnostics;

/// <summary>A linked folder for a check. A junction needs no symbolic link privilege, so no run skips the check.</summary>
internal static class Junction
{
    internal static void Create(string link, string target)
    {
        var start = new ProcessStartInfo("cmd.exe", ["/d", "/c", "mklink", "/J", link, target]) { RedirectStandardOutput = true };
        using var process = Process.Start(start)!;
        process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0) throw new InvalidOperationException($"mklink failed for {link}");
    }
}
