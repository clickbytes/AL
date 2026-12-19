using Microsoft.Win32.SafeHandles;
using System.Diagnostics;
using System.Text;

namespace AL.PtyProbe;

internal sealed record Observation(Portion Data, View Screen);

internal sealed class Capture
{
    private readonly object gate = new();
    private readonly Tail tail = new();
    private readonly Grid grid = new();
    private readonly Task drain;
    private bool closed;

    public Capture(SafeFileHandle pipe)
    {
        drain = Task.Factory.StartNew(() => Drain(pipe), CancellationToken.None,
                                     TaskCreationOptions.LongRunning, TaskScheduler.Default);
    }

    private void Drain(SafeFileHandle pipe)
    {
        using var source = new FileStream(pipe, FileAccess.Read);
        using var evidence = Console.OpenStandardError();
        byte[] buffer = new byte[4096];
        try
        {
            int n;
            while ((n = source.Read(buffer)) != 0)
            {
                if (Length + n > 2097152) throw new InvalidDataException("Transcript limit");
                evidence.Write(buffer, 0, n);
                lock (gate)
                {
                    grid.Feed(buffer.AsSpan(0, n));
                    tail.Append(buffer.AsSpan(0, n));
                    Monitor.PulseAll(gate);
                }
            }
        }
        finally
        {
            lock (gate) { closed = true; Monitor.PulseAll(gate); }
        }
    }

    public int Length { get { lock (gate) return tail.Length; } }
    public byte[] Snapshot() { lock (gate) return tail.Read(tail.Earliest).Changes; }
    internal Observation Read(int since)
    {
        lock (gate)
        {
            if (closed) throw new EndOfStreamException();
            return new(tail.Read(since), grid.Current());
        }
    }

    internal (long Tick, int Offset) Progress()
    {
        lock (gate) return (grid.Current().Tick, tail.Length);
    }

    internal (long Tick, int Offset) WaitPast(long tick)
    {
        lock (gate)
        {
            var screen = WaitFor(() => grid.Current().Tick > tick);
            return (screen.Tick, tail.Length);
        }
    }

    public void Expect(string token, int offset)
    {
        var bytes = Encoding.ASCII.GetBytes(token);
        WaitFor(() =>
        {
            var part = tail.Read(offset);
            if (part.Missing > 0) throw new InvalidDataException("Response no longer retained");
            return part.Changes.AsSpan().IndexOf(bytes) >= 0;
        });
    }

    private View WaitFor(Func<bool> ready)
    {
        var timer = Stopwatch.StartNew();
        lock (gate)
        {
            while (!ready())
            {
                if (closed) throw new EndOfStreamException();
                int left = 5000 - (int)timer.ElapsedMilliseconds;
                if (left <= 0) throw new TimeoutException("No fresh PTY evidence");
                Monitor.Wait(gate, left);
            }
            return grid.Current();
        }
    }

    public byte[] Finish()
    {
        if (!drain.Wait(5000)) throw new TimeoutException("PTY drain");
        grid.Dispose();
        return Snapshot();
    }
}
