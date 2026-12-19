using AL.IpcProbe;
using System.Diagnostics;

namespace AL.LiveIpcProbe;

internal sealed record Observation(string Phase, Command Request, Reply Response, double Milliseconds);
internal sealed record Result(List<Observation> Trace, TransferReport? Transfer);

internal sealed class Experiment(Stream control, Stream data)
{
    private readonly List<Observation> trace = [];
    private int resizes;
    private const int Samples = 32;

    public async Task<Result> Run(string mode, CancellationToken ct)
    {
        await Call("startup", "status", ct);
        for (int i = 0; i < 4; i++) await Call("warmup", "resize", ct);
        await Call("start", "begin", ct);
        if (mode == "flow")
        {
            using var cancel = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var reader = LoadPipe.Receive(data, cancel.Token);
            try
            {
                for (int i = 0; i < Samples; i++) await Call("flow", "resize", ct);
                if (trace[^1].Response.Load.Sent >= DataSource.Count)
                    throw new InvalidDataException("Stream finished before control samples");
                var transfer = await reader;
                await Call("end", "stop", ct);
                return new(trace, transfer);
            }
            finally
            {
                cancel.Cancel();
                try { await reader; } catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }
            }
        }

        await Task.Delay(100, ct);
        var blocked = await Call("stall", "status", ct);
        if (blocked.Depth != DataSource.Capacity || blocked.Accepted >= DataSource.Count)
            throw new InvalidDataException("Receiver did not block the writer");
        for (int i = 0; i < Samples; i++)
        {
            var now = await Call("stall", "resize", ct);
            if (now != blocked) throw new InvalidDataException("Producer advanced during stall");
        }
        if (mode == "abort")
        {
            await Call("end", "abort", ct);
            return new(trace, null);
        }
        var result = await LoadPipe.Receive(data, ct);
        await Call("resumed", "resize", ct);
        await Call("end", "stop", ct);
        return new(trace, result);
    }

    private async Task<LoadStats> Call(string phase, string op, CancellationToken ct)
    {
        bool resize = op == "resize";
        int n = resize ? ++resizes : 0;
        var cmd = new Command(trace.Count + 1, op, (short)(resize ? 92 + n % 23 : 0),
            (short)(resize ? 25 + n % 7 : 0));
        TimeSpan limit = TimeSpan.FromSeconds(phase == "startup" ? 10 : phase == "end" ? 5 : 2);
        using var request = CancellationTokenSource.CreateLinkedTokenSource(ct);
        request.CancelAfter(limit);
        var watch = Stopwatch.StartNew();
        await Wire.Write(control, cmd, request.Token);
        Reply reply;
        try { reply = await Wire.Read<Reply>(control, request.Token); }
        catch (OperationCanceledException ex) { throw new TimeoutException($"Timeout during {phase} {cmd}", ex); }
        watch.Stop();
        if (watch.Elapsed > limit || reply.Id != cmd.Id || reply.Seen != n ||
            (phase == "end" && reply.Stop is not { Exit: 79, ActiveAfter: 0, SameIdentity: true }))
            throw new InvalidDataException("Late or mismatched reply");
        trace.Add(new(phase, cmd, reply, watch.Elapsed.TotalMilliseconds));
        return reply.Load;
    }
}
