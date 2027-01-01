using AL.Session.Contracts;
using AL.Session.Transport;
using static AL.SessionHost.Tests.DirectoryFixture;

namespace AL.SessionHost.Tests;

internal static class OwnerLifetimeChecks
{
    internal static async Task RunAsync()
    {
        using var fixture = new DirectoryFixture();
        var a = fixture.A;
        Task<Reply> Send(Request r, CancellationToken token = default) => fixture.Send(r, token);
        Request New(string op, Guid client, Guid id = default, long epoch = 0) => fixture.New(op, client, id, epoch);
        Request Create(string shell = "fake") => fixture.Create(shell);

        long now = 0;
        var idle = new OwnerLifetime(fixture.Directory, () => now);
        now = 4999;
        Check(!idle.TryExpire() && idle.TryEnter());
        idle.Leave();
        now += 1;
        Check(!idle.TryExpire());
        Check(idle.TryEnter());
        now += 12000;
        Check(!idle.TryExpire());
        var retained = (await Send(Create())).Info!;
        idle.Leave();
        now += 30000;
        Check(!idle.TryExpire());
        await Send(New("close", a, retained.Id, retained.Epoch));
        now += 4999;
        Check(!idle.TryExpire());
        now++;
        Check(idle.TryExpire() && !idle.TryEnter());
        Console.WriteLine("PASS idle timer covers short visits, open lanes, detached PTY and final admission");
    }
}
