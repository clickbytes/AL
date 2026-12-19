using System.Buffers.Binary;
using System.Diagnostics;
using System.Security.Cryptography;

namespace AL.StreamProbe;

internal sealed record Pause(int Before, int After, double StartMs, double EndMs);
internal sealed record Received(int Count, string Digest, double LastMs, double MaxGapMs, Pause? Stall);

internal sealed class Sink(Scenario config, int id)
{
    private int count;
    public int Position => Volatile.Read(ref count);

    public async Task<Received> Run(Stopwatch timer, Func<int> others, Feed? local, Stream? pipe, CancellationToken ct)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[Scenario.Size];
        double last = 0, gap = 0;
        Pause? stall = null;
        for (int i = 0; i < config.Frames; i++)
        {
            if (id == 0 && i == config.Frames / 3)
            {
                var before = others();
                double start = timer.Elapsed.TotalMilliseconds;
                await Scenario.Until(timer, start + 2000, ct);
                stall = new(before, others(), start, timer.Elapsed.TotalMilliseconds);
            }
            if (local != null) buffer = await local.Take(ct);
            else await pipe!.ReadExactlyAsync(buffer, ct);
            if (buffer.Length != Scenario.Size || BinaryPrimitives.ReadInt32LittleEndian(buffer) != id ||
                BinaryPrimitives.ReadInt32LittleEndian(buffer.AsSpan(4)) != i ||
                buffer.AsSpan(8).ContainsAnyExcept((byte)(id + 1)))
                throw new InvalidDataException($"Frame {id}/{i}");
            sha.AppendData(buffer, 8, Scenario.Payload);
            Volatile.Write(ref count, i + 1);
            double now = timer.Elapsed.TotalMilliseconds;
            gap = Math.Max(gap, now - last);
            last = now;
        }
        return new(count, Convert.ToHexString(sha.GetHashAndReset()), last, gap, stall);
    }
}
