using System.Diagnostics;
using AL.Desktop;

internal static class WindowsRdpLauncherChecks
{
    internal static void Run()
    {
        var directory = Path.Combine(Path.GetTempPath(), "Windows", "System32");
        ProcessStartInfo Check(string host, int? port = null) => WindowsRdpLauncher.CreateStartInfo(
            new ConnectionProfile(Guid.NewGuid(), "RDP", ConnectionProtocol.Rdp, host, Port: port), directory);

        var defaultPort = Check("server.example");
        Equal(Path.Combine(directory, "mstsc.exe"), defaultPort.FileName);
        Equal(false, defaultPort.UseShellExecute);
        Equal(1, defaultPort.ArgumentList.Count);
        Equal("/v:server.example", defaultPort.ArgumentList[0]);

        Equal("/v:192.0.2.10:3390", Check("192.0.2.10", 3390).ArgumentList.Single());
        Equal("/v:[2001:db8::1]", Check("2001:db8::1").ArgumentList.Single());
        Equal("/v:[2001:db8::1]:3390", Check("2001:db8::1", 3390).ArgumentList.Single());

        foreach (var host in new[] { "", "-evil", "server /admin", "server\nname", "host:3389", "2001:db8::bad::1", "bad_name", "999.1.1.1", "127.1", "server.." })
            Throws<ArgumentException>(() => Check(host));
        foreach (var port in new[] { 0, -1, 65536 })
            Throws<ArgumentOutOfRangeException>(() => Check("server.example", port));
        Throws<ArgumentException>(() => WindowsRdpLauncher.CreateStartInfo(
            new ConnectionProfile(Guid.NewGuid(), "SSH", ConnectionProtocol.Ssh, "server.example"), directory));

        Console.WriteLine("PASS RDP launcher destination validation and argument construction");
    }

    private static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new Exception($"Expected {expected}; received {actual}.");
    }

    private static void Throws<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new Exception($"Expected {typeof(T).Name}.");
    }
}
