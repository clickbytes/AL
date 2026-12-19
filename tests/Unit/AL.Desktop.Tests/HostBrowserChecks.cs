using AL.Desktop;

internal static class HostBrowserChecks
{
    internal static void Run()
    {
        if (!OperatingSystem.IsWindows()) return;
        const string inventory = """
            [
              {"DefaultOwner":false},
              {"DefaultOwner":true,"Kind":"lab"},
              {"DefaultOwner":true,"Kind":"app","AppDirectory":"C:/another/artifacts/stage/app"},
              {"DefaultOwner":true,"Kind":"app","AppDirectory":"C:/AL/artifacts/żółty/app","HostPid":7,
               "HostVerified":true,"DesktopPath":"C:/AL/artifacts/żółty/app/AL.Desktop.exe","ShellPids":[41,42]},
              {"DefaultOwner":true,"Kind":"runtime","AppDirectory":"C:/AL/artifacts/session-runtime/abcdef0123",
               "HostPid":8,"HostVerified":false,"DesktopPath":null,"ShellPids":[]},
              {"DefaultOwner":true,"Kind":"app","AppDirectory":"C:/AL/artifacts/stage/app","HostPid":9,
               "HostVerified":true,"DesktopPath":"C:/AL/artifacts/other/app/AL.Desktop.exe","ShellPids":[53]}
            ]
            """;
        var entries = HostBrowser.Parse(inventory, @"C:\AL\artifacts");
        if (entries is not [{ Pid: 7, Label: "żółty", Shells: [41, 42], CanOpen: true },
            { Pid: 8, Label: "Release · abcdef01", Shells: [], CanOpen: false },
            { Pid: 9, CanOpen: false }])
            throw new InvalidOperationException("Host browsing scope or verification failed.");
        try
        {
            HostBrowser.OpenAsync(0).GetAwaiter().GetResult();
            throw new InvalidOperationException("Invalid host PID accepted.");
        }
        catch (ArgumentOutOfRangeException) { }
        Console.WriteLine("PASS host browser scope, registration, shell IDs and invalid selection");
    }
}
