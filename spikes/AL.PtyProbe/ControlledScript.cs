using System.Security.Cryptography;
using System.Text;

namespace AL.PtyProbe;

internal sealed class ControlledScript : IDisposable
{
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("AL-Job-");
    private string Marker => Path.Combine(folder.FullName, "entered.txt");

    private static string Quote(string value) => "'" + value.Replace("'", "''") + "'";

    public string Args => ArgsFor("--descendant");

    public static string ChildOnly(string task) =>
        "-NoLogo -NoProfile -NonInteractive -Command \"& " + Quote(Environment.ProcessPath!) + " " + task + "\"";

    public string ArgsFor(string task) =>
        "-NoLogo -NoProfile -NonInteractive -Command \"[IO.File]::WriteAllText(" +
        Quote(Marker) + ",'entered'); & " + Quote(Environment.ProcessPath!) + " " + task + "\"";

    public string CommandHash(string executable) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"\"{executable}\" {Args}")));

    public bool Entered()
    {
        try
        {
            if (File.ReadAllText(Marker) != "entered") throw new InvalidDataException("Invalid marker");
            return true;
        }
        catch (FileNotFoundException) { return false; }
    }

    public static int Child()
    {
        using var timeout = new Timer(_ => Environment.Exit(3), null, 15000, Timeout.Infinite);
        if (!AwaitRelease()) return 4;
        Console.WriteLine("AL-WORK-1");
        Thread.Sleep(Timeout.Infinite);
        return 3;
    }

    public static bool AwaitRelease()
    {
        using var self = ProcessLease.Observe((uint)Environment.ProcessId);
        Console.WriteLine($"AL-CHILD:{self.Pid}:{self.CreatedFileTime}:READY");
        // The only allowed work starts after the host verifies membership and identity.
        return Console.ReadKey(intercept: true).KeyChar == 'g';
    }

    public static (uint Pid, long Created) ReadChild(Capture capture)
    {
        capture.Expect(":READY", 0);
        string text = Encoding.UTF8.GetString(capture.Snapshot());
        const string prefix = "AL-CHILD:";
        var start = text.IndexOf(prefix, StringComparison.Ordinal);
        if (start < 0) throw new InvalidDataException("No child identity");
        var fields = text[(start + prefix.Length)..].Split(':');
        return (uint.Parse(fields[0]), long.Parse(fields[1]));
    }

    public void Dispose()
    {
        File.Delete(Marker);
        folder.Delete();
    }
}
