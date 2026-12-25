using AL.Session.Contracts;
using AL.Session.Transport;

namespace AL.SessionHost.Tests;

internal static class IdleChecks
{
    internal static async Task RunAsync()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var ct = limit.Token;
        var provider = new FakeProvider();
        var directory = new SessionDirectory(provider);
        var writer = Guid.NewGuid();
        var other = Guid.NewGuid();
        var generation = Guid.NewGuid();
        Request New(string op, Guid id = default, long epoch = 0) => new(op, Guid.NewGuid(), generation, writer, id, epoch);
        Task<Reply> Send(Request request) => directory.HandleAsync(request,
            new(request.RequestId, request.Generation, request.Client), false, ct);

        var session = (await Send(New("create") with { Text = "fake", Columns = 80, Rows = 24 })).Info!;
        var terminal = provider.Opened[0];

        // A client that never attached asks too: the answer takes no part in the terminal.
        foreach (var answer in new bool?[] { null, true, false })
        {
            terminal.IsIdle = answer;
            var reply = await Send(New("terminal.idle", session.Id) with { Client = other });
            Check(reply is { Error: null, Idle: { } idle } && idle.Idle == answer, $"idle answer {answer}");
        }
        Check((await Send(New("terminal.idle"))).Error == "invalid_session", "idle needs a session");
        Check((await Send(New("terminal.idle", Guid.NewGuid()))).Error == "session_missing", "idle of no terminal");
        Check((await Send(New("terminal.idle", session.Id) with { Text = "x" })).Error == "unexpected_text", "no text");

        terminal.IsIdle = true;
        Check((await Send(New("close.idle", session.Id))).Error == "invalid_epoch", "ending needs the writer epoch");
        Check((await Send(New("close.idle", session.Id, session.Epoch) with { Client = other })).Error == "not_attached",
            "ending needs attachment");
        await Send(New("attach", session.Id) with { Client = other });
        Check((await Send(New("close.idle", session.Id, session.Epoch) with { Client = other })).Error == "observer",
            "an observer cannot end");
        foreach (var answer in new bool?[] { false, null })
        {
            terminal.IsIdle = answer;
            Check((await Send(New("close.idle", session.Id, session.Epoch))).Error == "session_busy" &&
                terminal.Disposals == 0, $"a terminal that answers {answer?.ToString() ?? "unknown"} is not ended");
        }
        terminal.IsIdle = true;
        Check((await Send(New("close.idle", session.Id, session.Epoch))).Error is null && terminal.Disposals == 1,
            "an idle terminal ends");
        Check((await Send(New("list"))).Sessions!.Length == 0, "the ended terminal is removed");

        await directory.ReapAsync(true);
        Console.WriteLine("PASS idle query and ending an idle terminal");
    }

    private static void Check(bool success, string label)
    {
        if (!success) throw new InvalidOperationException(label);
    }
}
