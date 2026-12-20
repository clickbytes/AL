using AL.Session.Contracts;
using AL.Session.Transport;
using AL.SessionHost;
using AL.SessionHost.Tests;
using Modules;

internal static class ControlHandlerChecks
{
    internal static async Task RunAsync()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var ct = limit.Token;
        var creator = Guid.NewGuid();
        var observer = Guid.NewGuid();
        var generation = Guid.NewGuid();
        var provider = new FakeProvider();
        var directory = new SessionDirectory(provider);
        Request New(string op, Guid client, Guid id = default, long epoch = 0) =>
            new(op, Guid.NewGuid(), generation, client, id, epoch);
        Task<Reply> Send(Request request, bool data = false) =>
            directory.HandleAsync(request, new(request.RequestId, generation, request.Client), data, ct);

        var created = await Send(New("create", creator) with { Text = "fake", Columns = 80, Rows = 24 });
        var id = created.Info!.Id;
        var attach = New("attach", observer, id);
        var take = New("take", observer, id, 1);
        var claim = New("claim", observer, id, 1);
        var close = New("close", observer, id, 1);
        var detach = New("detach", observer, id);
        var list = New("list", observer);
        foreach (var request in new[] { list, attach, claim, take, detach, close })
        {
            Check((await Send(request, data: true)).Error == "wrong_channel");
            Check((await Send(request with { Text = "unexpected" })).Error == "unexpected_text");
        }
        Check((await Send(take)).Error == "not_attached");
        var history = New(TerminalHistoryPage.Operation, observer, id, 1) with { Text = "0/100/1" };
        Check((await Send(history)).Error == "not_attached");
        Check((await Send(history, data: true)).Error == "wrong_channel");
        foreach (var cursor in new[] { "0/100/0", "0/0/101", "0/10001/1", "-1/0/1", "1/2" })
            Check((await Send(history with { Text = cursor })).Error == "invalid_cursor");
        Check((await Send(list)).Sessions is [{ CanWrite: false, Epoch: 1 }]);
        Check((await Send(attach)).Info is { CanWrite: false });
        var page = await Send(history);
        Check(page.History is { First: 0, Rows: ["界"] });
        using (var wire = new MemoryStream())
        {
            var large = new string('界', TerminalHistoryPage.MaxCharacters);
            await Wire.SendAsync(wire, page with { History = page.History! with { Rows = [large] } }, ct);
            Check(wire.Length < 8 * 1024 * 1024);
            wire.Position = 0;
            Check((await Wire.ReadReplyAsync(wire, ct)).History?.Rows[0] == large);
        }
        Check((await Send(claim)).Info is { CanWrite: false, Epoch: 1 });
        Check((await Send(close)).Error == "observer");
        Check((await Send(take)).Info is { CanWrite: true, Epoch: 2 });
        Check((await Send(history)).Error == "stale_epoch");
        Check((await Send(close)).Error == "stale_epoch");
        Check((await Send(detach)) == new Reply(detach.RequestId, generation, observer));
        Check((await Send(claim with { Client = creator, Epoch = 3 })).Info is { CanWrite: true, Epoch: 4 });
        Check((await Send(close with { Client = creator, Epoch = 4 })).Error is null);
        Check(directory.Empty && provider.Opened.Single().Disposals == 1);
        Check((await Send(attach)).Error == "session_missing");
        await directory.ReapAsync(all: true);
        Check(provider.Opened.Single().Disposals == 1);

        var isolated = new OwnedSession(new FakeTerminal(2), "fake", creator, _ => Task.CompletedTask);
        IHandler<AttachSession, SessionInfo> handler = new OwnedSession.ControlHandler(isolated, observer);
        try
        {
            await handler.HandleAsync(new AttachSession(id), ct);
            throw new InvalidOperationException("Handler accepted a different session.");
        }
        catch (ModuleError failure) when (failure.Message == "session_missing") { }
        await isolated.EndAsync();
        Console.WriteLine("PASS typed control policy, client membership, epochs, takeover, detach and single reaping");
    }

    private static void Check(bool success)
    {
        if (!success) throw new InvalidOperationException("Typed control contract failed.");
    }
}
