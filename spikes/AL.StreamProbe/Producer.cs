using System.Diagnostics;
using System.Text.Json;
using AL.IpcProbe;

namespace AL.StreamProbe;

internal sealed record Request(int Id, string Op);
internal sealed record Reply(int Id, string Op, int First, int Total, Sent[]? End = null);

internal static class Protocol
{
    internal static async Task<T> Read<T>(Stream stream, CancellationToken ct) =>
        JsonSerializer.Deserialize<T>(await Frames.Read(stream, 16384, ct)) ??
        throw new InvalidDataException("Null control frame");

    internal static Task Send<T>(Stream stream, T value, CancellationToken ct) =>
        Frames.Write(stream, JsonSerializer.SerializeToUtf8Bytes(value), ct).AsTask();
}

internal sealed class Producer(Scenario config, Stream[]? outputs)
{
    internal Feed[] Feeds { get; } = Enumerable.Range(0, config.Sessions).Select(i => new Feed(config, i)).ToArray();
    private Task? running;
    private int sequence;

    public async Task<Reply> Execute(Request request, CancellationToken ct)
    {
        if (request.Id != ++sequence) throw new InvalidDataException("Order");
        Sent[]? end = null;
        switch (request.Op)
        {
            case "begin" when running == null:
                var timer = Stopwatch.StartNew();
                var work = Feeds.Select(f => f.Produce(timer, ct));
                if (outputs != null)
                    work = work.Concat(Feeds.Select((f, i) => f.Pipe(outputs[i], ct)));
                running = Task.WhenAll(work);
                break;
            case "status" when running != null:
                break;
            case "stop" when running != null:
                await running.WaitAsync(ct);
                end = Feeds.Select(f => f.End).ToArray();
                if (end.Any(x => x.Accepted != config.Frames || x.Written != config.Frames))
                    throw new InvalidDataException("Incomplete");
                break;
            default: throw new InvalidDataException("State");
        }
        return new(sequence, request.Op, Feeds[0].Position, Feeds.Sum(f => f.Position), end);
    }
}
