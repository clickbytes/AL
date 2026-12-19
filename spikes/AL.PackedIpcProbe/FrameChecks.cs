using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace AL.IpcProbe;

internal static class FrameChecks
{
    [ModuleInitializer]
    internal static void Check()
    {
        if (Environment.GetCommandLineArgs() is [_, "check"]) CheckAsync().GetAwaiter().GetResult();
    }

    private static async Task CheckAsync()
    {
        await Frames.CheckFailures();
        foreach (int length in new[] { 1, 512, 4093, 4097, 16388 })
        {
            using var stream = new MemoryStream();
            var data = new byte[length];
            new Random(length).NextBytes(data);
            await Frames.Write(stream, data, default);
            var wire = stream.ToArray();
            if (BinaryPrimitives.ReadInt32LittleEndian(wire) != length || !wire.AsSpan(4).SequenceEqual(data))
                throw new Exception("Incompatible framing");
            stream.Position = 0;
            var read = await Frames.Read(stream, length, default);
            if (!read.AsSpan().SequenceEqual(data) || stream.Position != stream.Length)
                throw new Exception("Incomplete roundtrip");
            using var cancel = new CancellationTokenSource();
            cancel.Cancel();
            try { await Frames.Write(stream, data, cancel.Token); throw new Exception("Cancellation"); }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested) { }
        }
        Console.WriteLine("PASS 5 wire sizes, cancellation, truncated and oversized frame");
    }
}
