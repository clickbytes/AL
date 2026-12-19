using System.Diagnostics;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace AL.PtyProbe;

// Bound the observed transcript but drain the kernel pipe to EOF even on overflow.
internal sealed class Capture
{
    internal const int Limit = 65536;
    private readonly object gate = new();
    private readonly MemoryStream raw = new();
    private readonly Task drain;
    private bool closed, overflow;

    public Capture(SafeFileHandle output) : this(new FileStream(output, FileAccess.Read)) { }

    internal Capture(Stream source) =>
        drain = Task.Factory.StartNew(() => Drain(source), CancellationToken.None,
            TaskCreationOptions.LongRunning, TaskScheduler.Default);

    private void Drain(Stream source)
    {
        try
        {
            using (source)
            {
                byte[] buffer = new byte[4096];
                int count;
                while ((count = source.Read(buffer)) != 0)
                {
                    lock (gate)
                    {
                        if (raw.Length + count > Limit) overflow = true;
                        if (!overflow) raw.Write(buffer, 0, count);
                        Monitor.PulseAll(gate);
                    }
                }
            }
        }
        finally
        {
            lock (gate)
            {
                closed = true;
                Monitor.PulseAll(gate);
            }
        }
    }

    public int Length { get { lock (gate) return (int)raw.Length; } }
    public byte[] Snapshot() { lock (gate) return raw.ToArray(); }

    public void Expect(string token, int offset)
    {
        var match = Encoding.UTF8.GetBytes(token);
        var timer = Stopwatch.StartNew();
        lock (gate)
        {
            while (true)
            {
                if (overflow) throw new InvalidDataException("Output exceeded 64 KiB");
                if (offset <= raw.Length && raw.GetBuffer().AsSpan(offset, (int)raw.Length - offset).IndexOf(match) >= 0) return;
                if (closed) throw new EndOfStreamException("PTY closed before response");
                var left = 7000 - timer.ElapsedMilliseconds;
                if (left <= 0) throw new TimeoutException($"Expected {token} from byte {offset}");
                Monitor.Wait(gate, (int)left);
            }
        }
    }

    public byte[] Finish()
    {
        if (!drain.Wait(3000)) throw new TimeoutException("ConPTY drain");
        if (overflow) throw new InvalidDataException("Output exceeded 64 KiB");
        return raw.ToArray();
    }
}
