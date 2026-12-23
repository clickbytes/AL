using AL.Session.Transport;

namespace AL.SessionHost.Tests;

/// <summary>A paste in parts whose window goes away, closed by the host.</summary>
internal static class OpenPasteChecks
{
    internal static async Task RunAsync()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var provider = new FakeProvider();
        var directory = new SessionDirectory(provider);
        var generation = Guid.NewGuid();
        Task<Reply> Send(Guid client, string op, Guid id = default, long epoch = 0, string? text = null)
        {
            var request = new Request(op, Guid.NewGuid(), generation, client, id, epoch) { Text = text };
            if (op == "create") request = request with { Text = "fake", Columns = 80, Rows = 24 };
            return directory.HandleAsync(request, new(request.RequestId, request.Generation, request.Client), false, limit.Token);
        }
        async Task<string> AfterAsync(string part, bool bracketed, bool takeover)
        {
            Guid writer = Guid.NewGuid(), other = Guid.NewGuid();
            var session = (await Send(writer, "create")).Info!;
            var terminal = provider.Opened[^1];
            Check((await Send(other, "attach", session.Id)).Error is null, "attach");
            Check((await Send(writer, "write", session.Id, session.Epoch, part)).Error is null, "write");
            terminal.Bracketed = bracketed;
            var reply = takeover ? await Send(other, "take", session.Id, session.Epoch)
                : await Send(writer, "detach", session.Id);
            Check(reply.Error is null, "change of the writer: " + reply.Error);
            Check(terminal.Written[0] == part, "the part itself");
            return string.Concat(terminal.Written.Skip(1));
        }

        foreach (var takeover in new[] { true, false })
        {
            Check(await AfterAsync("\e[200~first part", true, takeover) == "\e[201~", "an open paste is closed");
            Check(await AfterAsync("\e[200~whole\e[201~", true, takeover) == "", "a complete paste needs nothing");
            Check(await AfterAsync("typed", true, takeover) == "", "typed text needs nothing");
            Check(await AfterAsync("\e[200~first part", false, takeover) == "", "the program that pasted has ended");
        }
        await directory.ReapAsync(true);
        Console.WriteLine("PASS a paste that lost its window is closed for the program");
    }

    private static void Check(bool success, string label)
    {
        if (!success) throw new InvalidOperationException(label);
    }
}
