using AL.Session.Contracts;

namespace AL.Desktop;

internal static class PreferencesFallbackChecks
{
    private const string Notice = "Desktop settings could not be read. Using defaults.";

    internal static async Task RunAsync()
    {
        // An instance of its own keeps the check away from the real settings.
        var previous = Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE");
        Environment.SetEnvironmentVariable("AL_SESSION_INSTANCE", Guid.NewGuid().ToString("D"));
        var folder = DesktopDataFolder.Resolve("Desktop", "AL-preferences-tests", "unavailable", out var isolated);
        var passed = false;
        try
        {
            Check(isolated);
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, "preferences.json");
            File.WriteAllText(path, "{}");
            using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                await TerminalStartsAsync();
                await CustomShellSaysWhyAsync();
            }
            passed = true;
            Console.WriteLine("PASS unreadable settings start a terminal with the defaults and keep the connection");
        }
        finally
        {
            Environment.SetEnvironmentVariable("AL_SESSION_INSTANCE", previous);
            if (passed) Directory.Delete(folder, recursive: true);
            else Console.WriteLine($"Preferences check files are in {folder}");
        }
    }

    private static async Task TerminalStartsAsync()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var ct = limit.Token;
        var session = new SessionInfo(Guid.NewGuid(), "cmd", 123, 456, 1, true, false);
        using var peer = new SessionReconnectChecks.Peer(Guid.NewGuid());
        var opens = 0;
        await using var controller = new SessionController(new SessionConnection(token =>
        {
            opens++;
            return peer.OpenAsync(null, token);
        }));
        var connecting = controller.StartAsync();
        await peer.InventoryAsync(session, ct);
        await connecting.WaitAsync(ct);

        var creating = controller.CreateAsync("cmd", (80, 24));
        var served = ServeAsync();
        await Task.WhenAny(creating, served);
        Check(!creating.IsCompleted || creating.Result == session);
        await served;
        Check(await creating.WaitAsync(ct) == session);
        Check(opens == 1 && controller.Connected && controller.Current == session);
        Check(controller.Message == Notice);

        async Task ServeAsync()
        {
            var create = await peer.ReceiveAsync("create", ct);
            await peer.ReplyAsync(create, ct, session: session);
            var list = await peer.ReceiveAsync("list", ct);
            await peer.ReplyAsync(list, ct, sessions: [session]);
        }
    }

    private static async Task CustomShellSaysWhyAsync()
    {
        var report = "";
        var start = CustomShellStart.For(() => throw new InvalidOperationException("No review without settings."));
        Check(await start.ApproveAsync(null, text => report = text) is null);
        Check(report == "Desktop settings could not be read. Try again.");
    }

    private static void Check(bool success, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!success) throw new InvalidOperationException($"Preferences fallback check failed at line {line}");
    }
}
