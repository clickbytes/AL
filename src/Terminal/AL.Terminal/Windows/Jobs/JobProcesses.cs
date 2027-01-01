using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace AL.Terminal;

/// <summary>
/// The processes of a job, held open so that their end can be awaited. A job counts a process as gone before Windows has
/// closed what the process held, for example the folder that it ran in.
/// </summary>
internal sealed class JobProcesses : IDisposable
{
    // A process that hangs in a driver must not keep a close waiting.
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);
    private readonly List<SafeProcessHandle> processes;

    private JobProcesses(List<SafeProcessHandle> processes) => this.processes = processes;

    internal static JobProcesses Open(SafeFileHandle job)
    {
        var found = new List<SafeProcessHandle>();
        foreach (var id in ReadIds(job))
        {
            var process = Native.OpenProcess(Native.ProcessSynchronize | Native.ProcessQueryLimited, 0, id);
            // The ID may belong to another process by now.
            if (!process.IsInvalid && Native.IsProcessInJob(process, job, out var member) != 0 && member != 0) found.Add(process);
            else process.Dispose();
        }
        return new(found);
    }

    internal async Task WaitForEndAsync()
    {
        var started = Environment.TickCount64;
        foreach (var process in processes)
            while (Native.WaitForSingleObject(process, 0) != 0)
            {
                if (Environment.TickCount64 - started > Patience.TotalMilliseconds) return;
                await Task.Delay(5).ConfigureAwait(false);
            }
    }

    public void Dispose()
    {
        foreach (var process in processes) process.Dispose();
    }

    // Two counters, then the IDs. Without an answer the close still waits for the job itself.
    private static uint[] ReadIds(SafeFileHandle job)
    {
        for (var capacity = 64; capacity <= 64 * 1024; capacity *= 4)
        {
            var list = new nuint[capacity + 1];
            var read = Native.QueryInformationJobObject(job, Native.JobBasicProcessIdList, list,
                (uint)(list.Length * IntPtr.Size), 0);
            if (read != 0)
            {
                var count = (int)MemoryMarshal.Cast<nuint, uint>(list)[1];
                return list.Skip(1).Take(count).Select(id => (uint)id).ToArray();
            }
            if (Marshal.GetLastPInvokeError() != Native.ErrorMoreData) return [];
        }
        return [];
    }
}
