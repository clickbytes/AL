using System.Diagnostics;
using System.IO.Pipes;
using AL.Session.Contracts;
using AL.Session.Transport;
using AL.SessionHost.Tests;

internal static class ConnectionRefusalChecks
{
    internal static async Task RunAsync()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var ct = limit.Token;
        await HelloAsync(ct);
        await BindAsync(ct);
        await SequenceAsync(ct);
        await EnvelopeAsync(ct);
        await ReleaseAsync(dataOnly: false, ct);
        await ReleaseAsync(dataOnly: true, ct);
        Console.WriteLine("PASS refused hello, bind, sequence, version and ID; a lost client releases the writer");
    }

    private static async Task HelloAsync(CancellationToken ct)
    {
        await using var host = new PipeHost();
        foreach (var hello in new[]
        {
            PipeClient.Hello() with { Version = 2 }, PipeClient.Hello() with { RequestId = default },
            PipeClient.Hello() with { Sequence = 2 }
        })
        {
            using var pipe = await host.OpenAsync(false, ct);
            await Wire.SendAsync(pipe, hello, ct);
            Check(await EndedAsync(pipe, ct), $"no reply to {hello}");
        }
    }

    private static async Task BindAsync(CancellationToken ct)
    {
        await using var host = new PipeHost();
        using var control = await host.OpenAsync(false, ct);
        var hello = await PipeClient.ExchangeAsync(control, PipeClient.Hello(), ct);
        var bind = new Request("bind", Guid.NewGuid(), hello.Generation, hello.Client, Sequence: 1);

        using (var other = StartOtherProcess())
        {
            try
            {
                host.Peer = () => Process.GetProcessById(other.Id);
                using var data = await host.OpenAsync(true, ct);
                await Wire.SendAsync(data, bind, ct);
                Check(await EndedAsync(data, ct), "another process cannot bind the data lane");
            }
            finally
            {
                host.Peer = null;
                other.Kill();
            }
        }

        foreach (var refused in new[]
        {
            bind with { Generation = Guid.NewGuid() }, bind with { Client = Guid.NewGuid() },
            bind with { Sequence = 2 }, bind with { Version = 2 }, bind with { RequestId = default }
        })
        {
            using var data = await host.OpenAsync(true, ct);
            await Wire.SendAsync(data, refused, ct);
            Check(await EndedAsync(data, ct), $"no reply to {refused}");
        }

        using var bound = await host.OpenAsync(true, ct);
        Check((await PipeClient.ExchangeAsync(bound, bind, ct)).Error is null, "the client itself can still bind");
        using var second = await host.OpenAsync(true, ct);
        await Wire.SendAsync(second, bind, ct);
        Check(await EndedAsync(second, ct), "one data lane for each client");
    }

    private static async Task SequenceAsync(CancellationToken ct)
    {
        foreach (var wrong in new long[] { 1, 2, 4 })
        {
            await using var host = new PipeHost();
            using var lanes = await Lanes.OpenAsync(host, ct);
            Check((await lanes.ControlAsync(lanes.New("list") with { Sequence = 2 }, ct)).Error is null, "sequence 2");
            var create = lanes.New("create") with { Text = "fake", Columns = 80, Rows = 24, Sequence = wrong };
            Check((await lanes.ControlAsync(create, ct)).Error == SessionErrorCodes.BadSequence, $"sequence {wrong}");
            Check(await EndedAsync(lanes.Control, ct), "a wrong sequence ends the connection");
            Check(host.Provider.Opened.Count == 0, "the refused request has no effect");
        }
    }

    private static async Task EnvelopeAsync(CancellationToken ct)
    {
        await using var host = new PipeHost();
        using var client = await host.ConnectAsync(ct);
        var create = client.New("create") with { Text = "fake", Columns = 80, Rows = 24 };
        Check((await client.CallAsync(create with { Version = 2 }, ct)).Error == SessionErrorCodes.UnsupportedVersion,
            "unsupported_version");
        Check((await client.CallAsync(create with { RequestId = default }, ct)).Error == SessionErrorCodes.MissingId,
            "missing_id");
        Check((await client.CallAsync(create with { Client = Guid.NewGuid() }, ct)).Error ==
            SessionErrorCodes.WrongIdentity, "another client ID");
        Check((await client.CallAsync(create with { Generation = Guid.NewGuid() }, ct)).Error ==
            SessionErrorCodes.WrongIdentity, "another generation");
        Check(host.Provider.Opened.Count == 0, "no refused request has an effect");
        Check((await client.CallAsync(create, ct)).Error is null, "the connection stays usable");
    }

    private static async Task ReleaseAsync(bool dataOnly, CancellationToken ct)
    {
        await using var host = new PipeHost();
        using var writer = await Lanes.OpenAsync(host, ct);
        using var observer = await host.ConnectAsync(ct);
        var session = (await writer.ControlAsync(
            writer.New("create") with { Text = "fake", Columns = 80, Rows = 24, Sequence = 2 }, ct)).Info!;
        Check((await observer.CallAsync(observer.New("attach", session.Id), ct)).Info is { CanWrite: false }, "observer");
        var changed = observer.ReadAsync(observer.New("follow", session.Id) with { After = 0 }, ct);
        await host.Provider.Opened[0].Waiting.Task.WaitAsync(ct);

        if (dataOnly) writer.Data.Dispose();
        else writer.Dispose();
        var seen = await changed.WaitAsync(ct);
        Check(seen.Info is { CanWrite: false } info && info.Epoch == session.Epoch + 1, "the writer is released");
        Check((await observer.CallAsync(observer.New("claim", session.Id, session.Epoch + 1), ct)).Info is { CanWrite: true },
            "the observer can write now");
    }

    // A pipe that the host closes reads as its end.
    private static async Task<bool> EndedAsync(Stream pipe, CancellationToken ct)
    {
        try { return await pipe.ReadAsync(new byte[1], ct) == 0; }
        catch (IOException) { return true; }
    }

    private static Process StartOtherProcess() => Process.Start(new ProcessStartInfo(
        Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/d /c pause")
    { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true })!;

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }

    // Both lanes of one client, for requests that PipeClient would not send.
    private sealed class Lanes(NamedPipeClientStream control, NamedPipeClientStream data, Reply hello) : IDisposable
    {
        internal NamedPipeClientStream Control => control;
        internal NamedPipeClientStream Data => data;

        internal static async Task<Lanes> OpenAsync(PipeHost host, CancellationToken ct)
        {
            var control = await host.OpenAsync(false, ct);
            var hello = await PipeClient.ExchangeAsync(control, PipeClient.Hello(), ct);
            var data = await host.OpenAsync(true, ct);
            await PipeClient.ExchangeAsync(data,
                new("bind", Guid.NewGuid(), hello.Generation, hello.Client, Sequence: 1), ct);
            return new(control, data, hello);
        }

        internal Request New(string op) => new(op, Guid.NewGuid(), hello.Generation, hello.Client);

        internal Task<Reply> ControlAsync(Request request, CancellationToken ct) =>
            PipeClient.ExchangeAsync(control, request, ct);

        public void Dispose()
        {
            control.Dispose();
            data.Dispose();
        }
    }
}
