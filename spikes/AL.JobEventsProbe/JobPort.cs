using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace AL.PtyProbe;

internal sealed partial class JobObject
{
    internal void Associate(SafeFileHandle port, uint key)
    {
        const int AssociateCompletionPort = 7;
        var binding = new Native.PortBinding {
            CompletionKey = key, CompletionPort = port.DangerousGetHandle()
        };
        if (Native.SetInformationJobObject(handle, AssociateCompletionPort, ref binding,
                (uint)Marshal.SizeOf<Native.PortBinding>()) == 0)
            throw new Win32Exception();
        GC.KeepAlive(port);
    }
}

internal sealed record Packet(long ReceiptUs, string Stage, int Sequence, uint Code,
    ulong CompletionKey, ulong? ProcessId);

// Single reader. The queue is serviced only at explicit synchronization barriers.
internal sealed class JobPort : IDisposable
{
    private readonly SafeFileHandle port;
    private readonly Stopwatch clock = Stopwatch.StartNew();
    internal uint Key { get; } = (uint)Random.Shared.Next(1, int.MaxValue);
    internal List<Packet> Packets { get; } = [];
    internal long NowUs => clock.Elapsed.Ticks / 10;

    internal JobPort()
    {
        port = Native.CreateIoCompletionPort(-1, 0, 0, 1);
        if (port.IsInvalid) throw new Win32Exception();
    }

    internal void Bind(JobObject job) => job.Associate(port, Key);

    internal void Drain(string stage, int sequence = -1, int waitMs = 0)
    {
        const int WaitTimeout = 258;
        long deadline = NowUs + 1000L * waitMs;
        while (true)
        {
            uint wait = (uint)Math.Max(0, (deadline - NowUs + 999) / 1000);
            if (Native.GetQueuedCompletionStatus(port, out uint message, out nuint key,
                    out nuint value, wait) == 0)
            {
                int error = Marshal.GetLastPInvokeError();
                if (error != WaitTimeout || value != 0) throw new Win32Exception(error);
                if (NowUs < deadline) continue;
                return;
            }

            // lpOverlapped holds a PID for these job messages. Never dereference it.
            ulong? pid = message is 6 or 7 or 8 or 9 or 10 or 11 ? (ulong)value : null;
            Packets.Add(new(NowUs, stage, sequence, message, key, pid));
            if (Packets.Count > 128) throw new InvalidDataException("Unexpected notification volume");
        }
    }

    public void Dispose() => port.Dispose();
}
