using AL.IpcProbe;
using System.Buffers.Binary;
using System.Diagnostics;
using System.Security.Cryptography;

namespace AL.LiveIpcProbe;

internal sealed record LoadStats(int Accepted, int Depth, int Sent,
    int PreflightRefusals, int PreflightCancellations, int Waits);
internal sealed record TransferReport(int Received, long PayloadBytes, string Sha256, double Milliseconds);

internal sealed class LoadPipe(Stream output, byte[] seed)
{
    private readonly DataSource source = new(seed);
    private int sent;

    public LoadStats Snapshot() => new(source.Accepted, source.Depth, Volatile.Read(ref sent),
        source.PreflightRefusals, source.PreflightCancellations, source.BackpressureWaits);

    public async Task Pump(CancellationToken ct)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct);
        await source.Start(linked.Token);
        try
        {
            for (int i = 0; i < DataSource.Count; i++)
            {
                var frame = await source.Next(ct);
                await Frames.Write(output, frame, ct);
                Volatile.Write(ref sent, i + 1);
            }
        }
        finally
        {
            linked.Cancel();
            try { await source.Finish(); }
            catch (OperationCanceledException) when (linked.IsCancellationRequested) { }
        }
    }

    public static async Task<TransferReport> Receive(Stream input, CancellationToken ct)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var timer = Stopwatch.StartNew();
        for (int i = 0; i < DataSource.Count; i++)
        {
            var frame = await Frames.Read(input, DataSource.Size + 4, ct);
            if (frame.Length != DataSource.Size + 4 || BinaryPrimitives.ReadInt32LittleEndian(frame) != i)
                throw new InvalidDataException("Unexpected frame index or size");
            hash.AppendData(frame, 4, DataSource.Size);
            // Pace the consumer, including short bursts. Throttle counts towards the transfer time.
            if (i % 16 == 15)
            {
                double targetMs = (i + 1) * DataSource.Size * 1000.0 / (16 * 1024 * 1024);
                double delay = targetMs - timer.Elapsed.TotalMilliseconds;
                if (delay > 1) await Task.Delay(TimeSpan.FromMilliseconds(delay), ct);
            }
        }
        return new(DataSource.Count, DataSource.Count * DataSource.Size,
            Convert.ToHexString(hash.GetHashAndReset()), timer.Elapsed.TotalMilliseconds);
    }
}
