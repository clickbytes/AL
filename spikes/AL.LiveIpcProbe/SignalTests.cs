#if !POLL
using AL.PtyProbe;
using System.Text;

namespace AL.LiveIpcProbe;

internal static class SignalTests
{
    internal static void Run()
    {
        var bytes = Encoding.ASCII.GetBytes(new string('x', 4095) + "OK");
        var closed = new Capture(new MemoryStream(bytes));
        closed.Expect("xOK", 4094);
        try
        {
            closed.Expect("OK", 4096);
            throw new Exception("Found text before supplied offset");
        }
        catch (EndOfStreamException) { }
        if (!bytes.AsSpan().SequenceEqual(closed.Finish())) throw new Exception("Changed bytes");

        var full = new Capture(new MemoryStream(new byte[Capture.Limit]));
        if (full.Finish().Length != Capture.Limit) throw new Exception("Boundary");
        var large = new Capture(new MemoryStream(new byte[Capture.Limit + 1]));
        try
        {
            large.Finish();
            throw new Exception("Missing overflow");
        }
        catch (InvalidDataException) { }
        Console.WriteLine("PASS boundary, EOF, offset, split token, overflow");
    }
}
#endif
