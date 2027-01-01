using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace AL.SessionHost;

/// <summary>A wait of a few milliseconds. The ordinary clock of Windows rounds it up to about 16 ms.</summary>
internal static partial class PreciseDelay
{
    private const uint HighResolution = 2;
    private const uint AllAccess = 0x1F0003;

    internal static async Task WaitAsync(TimeSpan time, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var timer = Timer.Start(time);
        if (timer is null)
        {
            await Task.Delay(time, ct);
            return;
        }
        var elapsed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var wait = ThreadPool.RegisterWaitForSingleObject(timer, static (state, _) => ((TaskCompletionSource)state!).TrySetResult(),
            elapsed, Timeout.Infinite, executeOnlyOnce: true);
        try { await elapsed.Task.WaitAsync(ct); }
        finally { wait.Unregister(null); }
    }

    private sealed class Timer : WaitHandle
    {
        /// <summary>Null when Windows has no such timer. Then the ordinary clock has to do.</summary>
        internal static Timer? Start(TimeSpan time)
        {
            var handle = CreateWaitableTimerEx(0, null, HighResolution, AllAccess);
            // A negative time counts from now, in steps of 100 ns.
            if (handle != 0 && SetWaitableTimer(handle, -time.Ticks, 0, 0, 0, 0) != 0)
                return new Timer { SafeWaitHandle = new SafeWaitHandle(handle, ownsHandle: true) };
            if (handle != 0) new SafeWaitHandle(handle, ownsHandle: true).Dispose();
            return null;
        }
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateWaitableTimerExW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateWaitableTimerEx(nint security, string? name, uint flags, uint access);

    [LibraryImport("kernel32.dll")]
    private static partial int SetWaitableTimer(nint timer, in long due, int period, nint completion, nint argument, int resume);
}
