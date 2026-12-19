using System.Buffers.Binary;
using System.Diagnostics;

namespace AL.StreamProbe;

internal sealed record Scenario(int Sessions, int Rate, int Seconds)
{
    internal const int Payload = 16 * 1024, Size = Payload + 8, Capacity = 4;
    internal int PerSecond => Rate * 64 / Sessions;
    internal int Frames => Seconds * PerSecond;
    internal static Scenario Parse(string[] args)
    {
        var s = new Scenario(int.Parse(args[0]), int.Parse(args[1]), int.Parse(args[2]));
        if (s.Sessions is not (1 or 4 or 16 or 32) || s.Rate is not (1 or 5 or 20) ||
            s.Seconds is < 9 or > 600 || s.Seconds % 3 != 0)
            throw new ArgumentOutOfRangeException(nameof(args));
        return s;
    }

    internal static async Task Until(Stopwatch clock, double target, CancellationToken token)
    {
        while (target - clock.Elapsed.TotalMilliseconds >= 1)
            await Task.Delay(Math.Max(1, (int)(target - clock.Elapsed.TotalMilliseconds)), token);
    }

    internal static byte[] Frame(int id, int seq)
    {
        var bytes = GC.AllocateUninitializedArray<byte>(Size);
        BinaryPrimitives.WriteInt32LittleEndian(bytes, id);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4), seq);
        bytes.AsSpan(8).Fill((byte)(id + 1));
        return bytes;
    }
}
