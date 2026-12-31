using AL.Desktop;
using System.Net;

internal static class ContextActionChecks
{
    internal static void Run()
    {
        var actions = new ContextActionRegistry();
        var runs = 0;
        var inspect = new ContextAction("sample", "Sample", "test", () => { runs++; return Task.CompletedTask; });
        actions.Register(item => item.Local && item.Value == "sample" ? [inspect] : []);
        actions.Register(item => item.Local ? [inspect] : []);
        Equal(!actions.For("sample", false).Any() && actions.For(" sample ", true).Single() == inspect && runs == 0,
            "providers are scoped, deduplicated and deferred");
        Equal(PortHint.Find("Error: listen EADDRINUSE: address already in use :::5173") == 5173 &&
            PortHint.Find("localhost:1234/x") == 1234 && PortHint.Find("http://[::1]:8623/") == 8623 &&
            PortHint.Find("https://example.org:8080") is null && PortHint.Find("EADDRINUSE :::81234") is null, "local port hints");
        Equal(TextLenses.Translate(@"C:\a b\Łódź")?.Contains("/mnt/c/a b/Łódź") == true &&
            TextLenses.Translate(@"/mnt/d/work") == TextLenses.Translate(@"/d/work") &&
            TextLenses.Translate(@"\\remote\work") is null, "Windows, WSL and Git Bash path conversion");
        Equal(TextLenses.Swatch("#00ff0c") == TextLenses.Swatch("rgb(0, 255, 12)") &&
            TextLenses.Swatch("#00ff0c")?.G == 255 && TextLenses.Swatch("rgb(0,256,12)") is null, "color literals");
        Equal(TextLenses.Detect("1700000000000").Single().Body.Contains("2023-11-14") &&
            TextLenses.Detect("1700000000").Single().Body.Contains("2023-11-14"), "Unix seconds and milliseconds");
        Equal(TextLenses.Detect("HTTP/1.1 200 OK\r\nTest: header\r\n\r\n{\"ok\":true}").Single().Body
            .Contains("\"ok\": true"), "HTTP with JSON");
        Equal(TextLenses.IsCommit("a04B32e") && !TextLenses.IsCommit("-abcdef") &&
            !TextLenses.IsCommit("a04B32e^"), "Git arguments");
        Equal(new Handoff("echo x\r\nexit\t\u001b\n").Inline() == "echo x exit   ", "no keys or Enter in handoff");
        CheckListeners();
        var recent = new FileCollection();
        for (var i = 0; i < 36; i++) recent.Remember($"folder{i}");
        recent.Remember("FOLDER10");
        Equal(recent.Folders.Count == 30 && recent.Folders[0] == "FOLDER10" && !recent.Folders.Contains("folder10"),
            "bounded recent folders");
        Console.WriteLine("PASS context lenses, send input, local listener snapshots and recent folders");
    }

    private static void CheckListeners()
    {
        var ipv4 = new byte[28];
        ipv4[0] = 1;
        ipv4[8] = 127;
        ipv4[11] = 1;
        ipv4[12] = 0x1f;
        ipv4[13] = 0x90;
        ipv4[24] = 13;
        var listener = LocalListeners.Decode(ipv4, false).Single();
        Equal(listener == new LocalListener(IPAddress.Loopback, 8080, 13) &&
            listener.BrowserUrl == "http://127.0.0.1:8080/", "IPv4 owner and network byte order");
        var ipv6 = new byte[60];
        ipv6[0] = 1;
        ipv6[19] = 1;
        ipv6[25] = 80;
        ipv6[56] = 21;
        Equal(LocalListeners.Decode(ipv6, true).Single() == new LocalListener(IPAddress.IPv6Loopback, 80, 21),
            "IPv6 listener");
        var parents = new Dictionary<int, int> { [1] = 2, [2] = 3, [3] = 2 };
        Equal(ListenerProcesses.Owner(1, parents, [3]) == 3 && ListenerProcesses.Owner(1, parents, [4]) is null,
            "shell ancestry and cycles");
    }

    private static void Equal(bool ok, string detail)
    {
        if (!ok) throw new InvalidOperationException(detail);
    }
}
