using System.Runtime.InteropServices;
using AL.Session.Contracts;
using AL.Session.Transport;
using AL.SessionHost;
using AL.SessionHost.Tests;

internal static class RequestFailureChecks
{
    internal static async Task RunAsync()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var ct = limit.Token;
        await using var host = new PipeHost();
        using var client = await host.ConnectAsync(ct);
        var create = client.New("create") with { Text = "fake", Columns = 80, Rows = 24 };

        host.Provider.BeforeStart = _ => throw new COMException("injected");
        Check((await client.CallAsync(create, ct)).Error == SessionErrorCodes.ShellStartFailed, "failed start");
        host.Provider.BeforeStart = null;
        Check((await client.CallAsync(client.New("domains"), ct)).RootReservedSlots == 0, "a failed start keeps no slot");
        var session = (await client.CallAsync(create with { RequestId = Guid.NewGuid() }, ct)).Info!;
        var terminal = host.Provider.Opened.Single();

        terminal.Failure = new COMException("injected");
        var write = client.New("write", session.Id, session.Epoch) with { Text = "a" };
        Check((await client.CallAsync(write, ct)).Error == SessionErrorCodes.InputOutcomeUnknown, "failed write");
        var resize = client.New("resize", session.Id, session.Epoch) with { Columns = 90, Rows = 30 };
        Check((await client.CallAsync(resize, ct)).Error == SessionErrorCodes.HostFailure, "failed resize");
        Check((await client.CallAsync(client.New("terminal.prompts", session.Id), ct)).Error ==
            SessionErrorCodes.HostFailure, "failed route");
        terminal.Failure = new IOException("injected");
        Check((await client.CallAsync(write with { RequestId = Guid.NewGuid() }, ct)).Error ==
            SessionErrorCodes.InputOutcomeUnknown, "a broken input pipe");

        terminal.Failure = null;
        Check((await client.CallAsync(write with { RequestId = Guid.NewGuid() }, ct)).Error is null,
            "the connection and the terminal keep working");

        // A window that leaves in the middle of a paste, when the end cannot be written.
        terminal.Bracketed = true;
        Check((await client.CallAsync(write with { RequestId = Guid.NewGuid(), Text = "\e[200~a" }, ct)).Error is null,
            "open a paste");
        terminal.Failure = new COMException("injected");
        Check((await client.CallAsync(client.New("detach", session.Id), ct)).Error is null, "detach during a paste");
        Console.WriteLine("PASS failed start, write, resize and route return a code on an open connection");
    }

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }
}
