using System.Text;
using AL.Session.Contracts;
using AL.Session.Transport;

namespace AL.SessionHost.Tests;

internal static class SignalChecks
{
    internal static async Task RunAsync()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var ct = limit.Token;
        var provider = new FakeProvider();
        var directory = new SessionDirectory(provider);
        var client = Guid.NewGuid();
        var generation = Guid.NewGuid();
        Request New(string op, Guid id = default, long epoch = 0) => new(op, Guid.NewGuid(), generation, client, id, epoch);
        Task<Reply> Send(Request request) => directory.HandleAsync(request,
            new(request.RequestId, request.Generation, request.Client),
            request.Op is "read" or "follow" or "read.signals" or "follow.signals", ct);
        Task<Reply> Create() => Send(New("create") with { Text = "fake", Columns = 80, Rows = 24 });

        var first = (await Create()).Info!;
        var second = (await Create()).Info!;
        var third = (await Create()).Info!;
        var report = new ProgramReport(ProgramState.Blocked, ProgramBlock.Question, null, "claude", 7);
        provider.Opened[0].Program = report;
        provider.Opened[2].Program = report;
        provider.Opened[2].ProcessExited = true;
        Check((await Send(New("terminal.programs"))).Programs!.SequenceEqual([new SessionProgram(first.Id, report)]),
            "only live terminals with a report are listed");
        Check((await Send(New("terminal.programs", first.Id))).Error == "invalid_session", "programs take no session");
        Check((await Send(New("terminal.programs") with { Text = "x" })).Error == "unexpected_text", "programs take no text");

        var signals = new TerminalSignals(new(1, TerminalMouse.Drag, true));
        provider.Opened[0].Signals = signals;
        var read = await Send(New("read.signals", first.Id));
        Check(read is { Error: null, Info.Id: var id, Frame: not null, Signals: not null, EndReason: null } &&
            id == first.Id && read.Signals == signals, "read with signals");
        Check((await Send(New("read.signals", first.Id) with { After = 0 })) is { Frame: null, Signals: not null },
            "signals without a new frame");
        Check((await directory.HandleAsync(New("read.signals", first.Id), read, false, ct)).Error == "wrong_channel",
            "signals use the data channel");
        Check((await Send(New("read.signals"))).Error == "invalid_session", "signals need a session");
        Check((await Send(New("read.signals", first.Id) with { Text = "x" })).Error == "unexpected_text", "no text");
        Check((await Send(New("read.signals", first.Id) with { Client = Guid.NewGuid() })).Error == "not_attached",
            "signals need attachment");

        var follow = Send(New("follow.signals", second.Id) with { After = 0 });
        await provider.Opened[1].Waiting.Task.WaitAsync(ct);
        Check(!follow.IsCompleted, "follow with signals waits like follow");
        provider.Opened[1].Feed.SetResult();
        Check((await follow) is { Error: null, Signals: not null }, "follow with signals");

        var prompts = new TerminalPrompts(5, 2, [0, 3], @"C:\work", false);
        provider.Opened[0].Prompts = prompts;
        Check((await Send(New("terminal.prompts", first.Id))) is { Error: null, Prompts: var found } && found == prompts,
            "prompts of one terminal");
        var observer = Guid.NewGuid();
        await Send(New("attach", first.Id) with { Client = observer });
        Check((await Send(New("terminal.prompts", first.Id) with { Client = observer })).Prompts == prompts,
            "an observer reads prompts");
        Check((await Send(New("terminal.prompts", first.Id) with { Client = Guid.NewGuid() })).Error == "not_attached",
            "prompts need attachment");
        Check((await Send(New("terminal.prompts"))).Error == "invalid_session", "prompts need a session");
        Check((await Send(New("terminal.prompts", first.Id) with { Text = "x" })).Error == "unexpected_text", "no text");

        var plain = await Send(New("read", first.Id));
        using var stream = new MemoryStream();
        await Wire.SendAsync(stream, plain, ct);
        var json = Encoding.UTF8.GetString(stream.ToArray());
        Check(json.Contains("\"frame\"", StringComparison.OrdinalIgnoreCase) &&
            !json.Contains("signals", StringComparison.OrdinalIgnoreCase) &&
            !json.Contains("programs", StringComparison.OrdinalIgnoreCase) &&
            !json.Contains("prompts", StringComparison.OrdinalIgnoreCase), "a plain read has no new members");

        await directory.ReapAsync(true);
        Console.WriteLine("PASS terminal programs and reads with signals, with unchanged older replies");
    }

    private static void Check(bool success, string label)
    {
        if (!success) throw new InvalidOperationException(label);
    }
}
