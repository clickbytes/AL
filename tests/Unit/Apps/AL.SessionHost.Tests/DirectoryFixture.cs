using AL.Session.Contracts;
using AL.Session.Transport;

namespace AL.SessionHost.Tests;

/// <summary>A directory of sessions over fake terminals, and the requests of two clients to it.</summary>
internal sealed class DirectoryFixture : IDisposable
{
    // Only ends a check that hangs. It does not measure speed.
    private readonly CancellationTokenSource limit = new(CheckLimits.Hang);
    private readonly Guid generation = Guid.NewGuid();

    internal DirectoryFixture() => Directory = new SessionDirectory(Provider);

    internal Guid A { get; } = Guid.NewGuid();
    internal Guid B { get; } = Guid.NewGuid();
    internal FakeProvider Provider { get; } = new();
    internal SessionDirectory Directory { get; }
    internal CancellationToken Token => limit.Token;

    internal Task<Reply> Send(Request r, CancellationToken token = default) =>
        Directory.HandleAsync(r, new(r.RequestId, r.Generation, r.Client), r.Op is "read",
            token.CanBeCanceled ? token : Token);

    internal Request New(string op, Guid client, Guid id = default, long epoch = 0) =>
        new(op, Guid.NewGuid(), generation, client, id, epoch);

    internal Request Create(string shell = "fake") => New("create", A) with { Text = shell, Rows = 24, Columns = 80 };

    internal static void Check(bool success, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
    {
        if (!success) throw new InvalidOperationException($"Failed at line {line}");
    }

    public void Dispose() => limit.Dispose();
}
