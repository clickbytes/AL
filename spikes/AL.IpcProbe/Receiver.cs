using System.Buffers.Binary;
using System.Diagnostics;
using System.Security.Cryptography;

namespace AL.IpcProbe;

internal sealed class Receiver(IPeer peer, byte[] seed)
{
    private int frames;
    public int Received => Volatile.Read(ref frames);

    public async Task<Transfer> Run(CancellationToken ct)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var watch = Stopwatch.StartNew();
        int position = 0;
        for (int i = 0; i < DataSource.Count; i++)
        {
            byte[] frame = await peer.Receive(ct);
            if (frame.Length != DataSource.Size + 4 || BinaryPrimitives.ReadInt32LittleEndian(frame) != i)
                throw new InvalidDataException("frame sequence");
            for (int at = 4; at < frame.Length;)
            {
                int length = Math.Min(seed.Length - position, frame.Length - at);
                if (!frame.AsSpan(at, length).SequenceEqual(seed.AsSpan(position, length)))
                    throw new InvalidDataException("payload mismatch");
                at += length;
                position = (position + length) % seed.Length;
            }
            hash.AppendData(frame, 4, DataSource.Size);
            Volatile.Write(ref frames, i + 1);
        }
        watch.Stop();
        return new Transfer(Received * DataSource.Size, watch.Elapsed.TotalMilliseconds,
            Convert.ToHexString(hash.GetHashAndReset()));
    }
}

internal sealed record Transfer(int PayloadBytes, double TransferMs, string Sha256);
