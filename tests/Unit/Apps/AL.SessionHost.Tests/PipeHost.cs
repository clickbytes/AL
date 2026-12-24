using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Principal;
using AL.Session.Transport;
using AL.SessionHost;

namespace AL.SessionHost.Tests;

/// <summary>The listeners of the host on pipes with a random name. The peer is always this process.</summary>
internal sealed class PipeHost : IAsyncDisposable
{
    private readonly string name = "AL-test-" + Guid.NewGuid().ToString("N");
    private readonly CancellationTokenSource stop = new();

    internal PipeHost()
    {
        Directory = new SessionDirectory(Provider);
        Lifetime = new OwnerLifetime(Directory, () => Environment.TickCount64);
        var listeners = new Listeners(name + "-control", name + "-data", Authenticate,
            new ClientRegistry(Directory), Lifetime, Create);
        Workers = listeners.Start(stop.Token);
    }

    internal FakeProvider Provider { get; } = new();
    internal SessionDirectory Directory { get; }
    internal OwnerLifetime Lifetime { get; }
    internal Task[] Workers { get; }
    /// <summary>Runs for every connection before it is served.</summary>
    internal Action? Accepted { get; set; }
    /// <summary>The process that the connections accepted from now on belong to, if not this one.</summary>
    internal Func<Process>? Peer { get; set; }

    /// <summary>From now on no further pipe instance can be created.</summary>
    internal bool Exhausted { get; set; }

    private NamedPipeServerStream Create(string pipe) => Exhausted ? throw new IOException("injected")
        : new(pipe, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte,
            Installation.Options);

    private Process Authenticate(NamedPipeServerStream pipe)
    {
        Accepted?.Invoke();
        return Peer?.Invoke() ?? Process.GetCurrentProcess();
    }

    internal async Task<NamedPipeClientStream> OpenAsync(bool data, CancellationToken ct)
    {
        var pipe = new NamedPipeClientStream(".", name + (data ? "-data" : "-control"), PipeDirection.InOut,
            Installation.Options, TokenImpersonationLevel.Identification);
        try { await pipe.ConnectAsync(ct); }
        catch
        {
            pipe.Dispose();
            throw;
        }
        return pipe;
    }

    internal Task<PipeClient> ConnectAsync(CancellationToken ct) => PipeClient.ConnectAsync(this, ct);

    internal Task StopAsync()
    {
        stop.Cancel();
        return Task.WhenAll(Workers);
    }

    public async ValueTask DisposeAsync()
    {
        // A faulted listener is the finding of a check, not of the disposal.
        try { await StopAsync().WaitAsync(TimeSpan.FromSeconds(20)); }
        catch (Exception) when (Workers.Any(worker => worker.IsFaulted)) { }
        await Directory.ReapAsync(all: true);
        stop.Dispose();
    }
}

internal sealed class PipeClient : IDisposable
{
    private readonly NamedPipeClientStream control, data;
    private long controlSequence = 1, dataSequence = 1;

    private PipeClient(NamedPipeClientStream control, NamedPipeClientStream data, Reply hello)
    {
        this.control = control;
        this.data = data;
        Id = hello.Client;
        Generation = hello.Generation;
    }

    internal Guid Id { get; }
    internal Guid Generation { get; }

    internal static Request Hello() => new("hello", Guid.NewGuid(), default, default, Sequence: 1);

    internal static async Task<PipeClient> ConnectAsync(PipeHost host, CancellationToken ct)
    {
        var control = await host.OpenAsync(false, ct);
        NamedPipeClientStream? data = null;
        try
        {
            var hello = await ExchangeAsync(control, Hello(), ct);
            if (hello.Error is not null) throw new InvalidOperationException(hello.Error);
            data = await host.OpenAsync(true, ct);
            await ExchangeAsync(data, new("bind", Guid.NewGuid(), hello.Generation, hello.Client, Sequence: 1), ct);
            return new(control, data, hello);
        }
        catch
        {
            control.Dispose();
            data?.Dispose();
            throw;
        }
    }

    internal static async Task<Reply> ExchangeAsync(Stream pipe, Request request, CancellationToken ct)
    {
        await Wire.SendAsync(pipe, request, ct);
        return await Wire.ReadReplyAsync(pipe, ct);
    }

    internal Request New(string op, Guid session = default, long epoch = 0) =>
        new(op, Guid.NewGuid(), Generation, Id, session, epoch);

    internal Task<Reply> CallAsync(Request request, CancellationToken ct) =>
        ExchangeAsync(control, request with { Sequence = ++controlSequence }, ct);

    internal Task<Reply> ReadAsync(Request request, CancellationToken ct) =>
        ExchangeAsync(data, request with { Sequence = ++dataSequence }, ct);

    public void Dispose()
    {
        control.Dispose();
        data.Dispose();
    }
}
