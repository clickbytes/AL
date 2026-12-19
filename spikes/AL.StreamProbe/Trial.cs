using System.Diagnostics;

namespace AL.StreamProbe;

internal sealed record Observation(int Id, double At, double Latency, int First, int Total, int Read);
internal sealed record Sample(double StartMs, double StopMs, double DataMs,
    Received[] Receivers, Sent[] Senders, List<Observation> Trace);

internal sealed class Trial(Scenario config, Producer? local, Transport? ipc)
{
    private int sequence;
    private readonly List<Observation> trace = [];
    private readonly Stopwatch clock = new();
    private readonly Sink[] sinks = Enumerable.Range(0, config.Sessions).Select(i => new Sink(config, i)).ToArray();

    private async Task<(Reply Response, double Elapsed)> Call(string op, CancellationToken token)
    {
        int limit = op == "stop" ? 5000 : 2000;
        using var requestTimeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        requestTimeout.CancelAfter(limit);
        var ct = requestTimeout.Token;
        var request = new Request(++sequence, op);
        double start = clock.Elapsed.TotalMilliseconds;
        Reply reply;
        if (local != null) reply = await local.Execute(request, token).WaitAsync(ct);
        else
        {
            await Protocol.Send(ipc!.Control, request, ct);
            reply = await Protocol.Read<Reply>(ipc.Control, ct);
        }
        var elapsed = clock.Elapsed.TotalMilliseconds - start;
        if (reply.Id != request.Id || reply.Op != op || elapsed >= limit)
            throw new InvalidDataException("Stale or late reply");
        if (op == "status") trace.Add(new(sequence, start, elapsed, reply.First, reply.Total,
            sinks.Sum(s => s.Position)));
        return (reply, elapsed);
    }

    public async Task<Sample> Run(CancellationToken token)
    {
        var streams = ipc?.Data;
        clock.Start();
        var begin = await Call("begin", token);
        int Others() => sinks.Skip(1).Sum(s => s.Position);
        var readers = sinks.Select((s, i) => s.Run(clock, Others, local?.Feeds[i], streams?[i], token)).ToArray();
        for (int i = 0; i < config.Seconds; i++)
        {
            await Scenario.Until(clock, 500 + i * 1000, token);
            for (int j = 0; j < 4; j++) await Call("status", token);
        }
        var received = await Task.WhenAll(readers).WaitAsync(token);
        double elapsed = clock.Elapsed.TotalMilliseconds;
        var stop = await Call("stop", token);
        return new(begin.Elapsed, stop.Elapsed, elapsed, received, stop.Response.End!, trace);
    }
}
