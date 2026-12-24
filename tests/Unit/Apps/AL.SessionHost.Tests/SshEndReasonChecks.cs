using AL.Session.Contracts;
using AL.Session.Transport;
using AL.SessionHost;
using AL.SessionHost.Tests;

internal sealed class SshEndReasonChecks
{
    private readonly FakeProvider provider = new();
    private readonly SessionDirectory directory;
    private readonly Guid generation = Guid.NewGuid();
    private readonly Guid first = Guid.NewGuid();
    private readonly Guid second = Guid.NewGuid();
    private readonly ManualClock clock = new();
    private readonly CancellationToken ct;

    private SshEndReasonChecks(CancellationToken ct)
    {
        this.ct = ct;
        directory = new SessionDirectory(provider, sshExecutable: () => @"C:\fixture\ssh.exe", clock: clock);
    }

    internal static async Task RunAsync()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await new SshEndReasonChecks(limit.Token).EveryClientReadsAsync();
        await new SshEndReasonChecks(limit.Token).OtherEndsAsync();
        await new SshEndReasonChecks(limit.Token).SilentClientAsync();
        Console.WriteLine("PASS a dropped SSH session stays until every attached client has read why");
    }

    private async Task EveryClientReadsAsync()
    {
        var id = await StartAsync();
        Check((await SendAsync("attach", second, id)).Error is null, "attach");
        End(255);
        await directory.ReapAsync();
        // A read that does not carry the reason does not count.
        Check((await ReadAsync("read", first, id)) is { Error: null, EndReason: null }, "plain read");
        await directory.ReapAsync();
        Check((await ReadAsync("read.ssh", first, id)).EndReason == SessionErrorCodes.SshTransportFailure,
            "the first client reads the reason");
        await directory.ReapAsync();
        Check((await ReadAsync("follow.signals", second, id)).EndReason == SessionErrorCodes.SshTransportFailure,
            "the second client reads the reason");
        await directory.ReapAsync();
        Check(directory.Empty && provider.Opened.Single().Disposals == 1, "removed once both have it");
    }

    private async Task OtherEndsAsync()
    {
        var id = await StartAsync();
        End(0);
        await directory.ReapAsync();
        Check(directory.Empty, "an ordinary exit is removed at once");

        id = await StartAsync();
        Check((await SendAsync("detach", first, id)).Error is null, "detach");
        End(255);
        await directory.ReapAsync();
        Check(directory.Empty, "nobody is attached, so it is removed at once");

        id = await StartAsync();
        End(255);
        await directory.ReapAsync();
        Check(!directory.Empty, "waits for the attached client");
        await directory.DisconnectAsync(first);
        await directory.ReapAsync();
        Check(directory.Empty, "a client that left is not waited for");

        await StartAsync();
        End(255);
        await directory.ReapAsync();
        await directory.ReapAsync(all: true);
        Check(directory.Empty && provider.Opened.All(t => t.Disposals == 1), "a shutdown does not wait");
    }

    private async Task SilentClientAsync()
    {
        await StartAsync();
        End(255);
        await directory.ReapAsync();
        clock.Advance(2999);
        await directory.ReapAsync();
        Check(!directory.Empty, "waits for almost three seconds");
        clock.Advance(1);
        await directory.ReapAsync();
        Check(directory.Empty && provider.Opened.Single().Disposals == 1, "gone after three seconds");
    }

    private void End(int code)
    {
        var terminal = provider.Opened[^1];
        terminal.ExitCode = code;
        terminal.ProcessExited = true;
    }

    private async Task<Guid> StartAsync()
    {
        var request = New("create.ssh", first) with { Columns = 80, Rows = 24, Ssh = new("jumpbox") };
        var reply = await directory.HandleAsync(request, new(request.RequestId, generation, first), false, ct);
        return reply.Info!.Id;
    }

    private Request New(string op, Guid client, Guid id = default) => new(op, Guid.NewGuid(), generation, client, id);

    private Task<Reply> SendAsync(string op, Guid client, Guid id)
    {
        var request = New(op, client, id);
        return directory.HandleAsync(request, new(request.RequestId, generation, client), false, ct);
    }

    private Task<Reply> ReadAsync(string op, Guid client, Guid id)
    {
        var request = New(op, client, id);
        return directory.HandleAsync(request, new(request.RequestId, generation, client), true, ct);
    }

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }

    private sealed class ManualClock : TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => ticks;
        internal void Advance(int milliseconds) => ticks += TimeSpan.FromMilliseconds(milliseconds).Ticks;
    }
}
