using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;

/// <summary>A synthetic folder that is removed on success and kept on failure.</summary>
internal static class Fixture
{
    internal static void Check([DoesNotReturnIf(false)] bool success, string reason)
    {
        if (!success) throw new InvalidOperationException(reason);
    }

    internal static void Run(string prefix, Action<string> checks)
    {
        var root = Directory.CreateTempSubdirectory(prefix);
        try { checks(root.FullName); }
        catch
        {
            Console.WriteLine($"KEPT {root.FullName}");
            throw;
        }
        root.Delete(recursive: true);
    }

    internal static string Native(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.Copy(Path.Combine(Environment.SystemDirectory, "where.exe"), path);
        return path;
    }

    // A junction needs no symbolic link privilege.
    internal static void Junction(string link, string target)
    {
        var start = new ProcessStartInfo("cmd.exe", ["/c", "mklink", "/J", link, target]) { RedirectStandardOutput = true };
        using var process = Process.Start(start)!;
        process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Check(process.ExitCode == 0, "junction fixture");
    }
}
