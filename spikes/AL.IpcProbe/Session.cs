using System.Text.Json;

namespace AL.IpcProbe;

internal sealed class Session(DataSource data, Stream? output)
{
    private Task? pump;
    private int width;
    public bool Stopped { get; private set; }

    public async ValueTask<byte[]> Handle(byte[] json, CancellationToken ct)
    {
        var request = JsonSerializer.Deserialize(json, Wire.Default.Request) ?? throw new InvalidDataException();
        switch (request.Op)
        {
            case "resize":
                width = request.Width is >= 1 and <= 4096 ? request.Width : throw new InvalidDataException();
                break;
            case "begin":
                await data.Start(ct);
                if (output != null) pump = SendData(output, ct);
                break;
            case "stop":
                await data.Finish().WaitAsync(ct);
                if (pump != null) await pump.WaitAsync(ct);
                Stopped = true;
                break;
            default:
                throw new InvalidDataException("unknown command");
        }
        return JsonSerializer.SerializeToUtf8Bytes(
            new Ack(request.Id, width, data.Accepted, data.Depth), Wire.Default.Ack);
    }

    private async Task SendData(Stream stream, CancellationToken ct)
    {
        for (int i = 0; i < DataSource.Count; i++)
            await Frames.Write(stream, await data.Next(ct), ct);
    }
}
