using System.Diagnostics;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace AL.PtyProbe;

internal sealed class Capture
{
    private readonly object gate = new();
    private readonly MemoryStream raw = new();
    private readonly Task drain;

    public Capture(SafeFileHandle output)
    {
        drain = Task.Factory.StartNew(() => Drain(output), TaskCreationOptions.LongRunning);
    }

    private void Drain(SafeFileHandle output)
    {
        using var source = new FileStream(output, FileAccess.Read);
        byte[] buffer = new byte[4096];
        int count;
        bool overflow = false;
        while ((count = source.Read(buffer)) != 0)
        {
            lock (gate)
            {
                // Keep draining even after a failure so ClosePseudoConsole cannot block on output.
                if (raw.Length + count > 65536) overflow = true;
                if (!overflow) raw.Write(buffer, 0, count);
            }
        }
        if (overflow) throw new InvalidDataException("Output exceeded 64 KiB");
    }

    public int Length { get { lock (gate) return (int)raw.Length; } }

    public byte[] Snapshot() { lock (gate) return raw.ToArray(); }

    public void Expect(string token, int offset)
    {
        var match = Encoding.UTF8.GetBytes(token);
        var timer = Stopwatch.StartNew();
        do
        {
            lock (gate)
            {
                if (raw.GetBuffer().AsSpan(offset, (int)raw.Length - offset).IndexOf(match) >= 0)
                    return;
            }
            if (drain.IsCompleted) break;
            Thread.Sleep(10);
        } while (timer.ElapsedMilliseconds < 7000);
        throw new TimeoutException($"Expected {token} from byte {offset}");
    }

    public byte[] Finish()
    {
        if (!drain.Wait(3000)) throw new TimeoutException("ConPTY drain");
        return raw.ToArray();
    }
}
