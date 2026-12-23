using System.IO.Pipes;
using AL.Desktop;
using AL.Session.Client;
using AL.Session.Contracts;
using AL.Session.Transport;

internal static class ConnectionSignalChecks
{
    private static readonly TerminalSignals Signals = new(new(1, TerminalMouse.None, false));

    internal static async Task RunAsync()
    {
        CheckAttachment();
        foreach (var ssh in new[] { false, true })
        {
            var suffix = ssh ? ".ssh" : "";
            var current = await ReadTwiceAsync(ssh, _ => null);
            Check(current.Ops is ["follow.signals", "follow.signals"], "a current host follows with signals");
            Check(current.Views.All(view => view.Signals == Signals), "the signals arrive with the view");

            var older = await ReadTwiceAsync(ssh, op => op == "follow.signals" ? SessionErrorCodes.UnknownOp : null);
            Check(older.Ops.SequenceEqual(["follow.signals", "follow" + suffix, "follow" + suffix]),
                "an older host is asked for signals once");

            var oldest = await ReadTwiceAsync(ssh, op => op.StartsWith("follow", StringComparison.Ordinal)
                ? SessionErrorCodes.WrongChannel : null);
            Check(oldest.Ops.SequenceEqual(["follow.signals", "follow" + suffix, "read" + suffix, "read" + suffix]),
                "the oldest host is polled");
            Check(older.Views.Concat(oldest.Views).All(view => view.Signals is null), "old hosts carry no signals");

            if (ssh)
                Check(current.Views.Concat(older.Views).Concat(oldest.Views)
                    .All(view => view.EndReason == SessionErrorCodes.SshTransportFailure), "SSH end reasons survive every path");
        }
        Console.WriteLine("PASS terminal signals: one fallback per connection, SSH end reasons, reset with the attachment");
    }

    private static void CheckAttachment()
    {
        var session = new SessionInfo(Guid.NewGuid(), "cmd", 1, 1, 1, true, false);
        var state = new AttachmentState();
        state.Reset(session);
        Check(state.Signals == TerminalSignals.None, "a new attachment has no signals");
        Check(state.Apply(new(session, null, Signals: Signals)) && state.Signals == Signals,
            "signals apply without a frame");
        Check(state.Apply(new(session, null)) && state.Signals == Signals, "a reply without signals keeps them");
        state.Reset(session);
        Check(state.Signals == TerminalSignals.None, "reattaching resets the signals");
        state.Apply(new(session, null, Signals: Signals));
        state.Reset();
        Check(state.Signals == TerminalSignals.None, "detaching resets the signals");
    }

    private static async Task<(List<string> Ops, View[] Views)> ReadTwiceAsync(bool ssh, Func<string, string?> refuse)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var name = $"al-signals-{Guid.NewGuid():N}";
        using var server = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        var data = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        await Task.WhenAll(server.WaitForConnectionAsync(limit.Token), data.ConnectAsync(limit.Token));
        var generation = Guid.NewGuid();
        var client = Guid.NewGuid();
        var session = new SessionInfo(Guid.NewGuid(), ssh ? "ssh" : "cmd", 1, 1, 1, true, false);
        var ops = new List<string>();
        var host = Task.Run(async () =>
        {
            try
            {
                while (true)
                {
                    var request = await Wire.ReadRequestAsync(server, limit.Token);
                    ops.Add(request.Op);
                    var reply = new Reply(request.RequestId, generation, client);
                    await Wire.SendAsync(server, refuse(request.Op) is { } error ? reply with { Error = error } : reply with
                    {
                        Info = session,
                        EndReason = ssh ? SessionErrorCodes.SshTransportFailure : null,
                        Signals = request.Op.EndsWith(".signals", StringComparison.Ordinal) ? Signals : null
                    }, limit.Token);
                }
            }
            catch (Exception failure) when (failure is IOException or OperationCanceledException or ObjectDisposedException) { }
        });
        View[] views;
        await using (var connection = new Connection(new SessionClient(new(new NamedPipeClientStream(".", name + "-idle"), default), new(data, default),
            new Reply(Guid.NewGuid(), generation, client))))
        {
            Task<View> ReadAsync() => ssh ? connection.ReadSshAsync(session.Id, -1, limit.Token)
                : connection.ReadAsync(session.Id, -1, limit.Token);
            views = [await ReadAsync(), await ReadAsync()];
        }
        server.Dispose();
        await host;
        return (ops, views);
    }

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }
}
