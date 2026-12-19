using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace AL.PtyProbe;

internal sealed partial class JobObject : IDisposable
{
    private readonly SafeFileHandle handle;

    internal JobObject(uint maxProcesses)
    {
        const uint ActiveProcess = 8;
        handle = Native.CreateJobObjectW(0, 0);
        if (handle.IsInvalid) throw new Win32Exception();
        Native.JobLimits limits = new() {
            Flags = KillOnClose | ActiveProcess, ActiveProcessLimit = maxProcesses
        };
        if (Native.SetInformationJobObject(handle, ExtendedLimitInformation, ref limits,
                (uint)Marshal.SizeOf<Native.JobLimits>()) == 0)
        {
            var error = new Win32Exception();
            handle.Dispose();
            throw error;
        }
    }

    private SafeFileHandle QueryOnly()
    {
        const uint JobQuery = 4;
        nint currentProcess = -1;
        if (Native.DuplicateHandle(currentProcess, handle, currentProcess, out var copy,
                JobQuery, 0, 0) == 0)
            throw new Win32Exception();
        return copy;
    }

    internal (bool Success, int Error) Assign(ProcessLease process, bool queryOnly)
    {
        using var restricted = queryOnly ? QueryOnly() : null;
        bool success = Native.AssignProcessToJobObject(restricted ?? handle, process.Handle) != 0;
        return (success, success ? 0 : Marshal.GetLastPInvokeError());
    }

    internal bool Contains(ProcessLease process)
    {
        if (Native.IsProcessInJob(process.Handle, handle, out var member) == 0)
            throw new Win32Exception();
        return member != 0;
    }

    internal uint Active() => Accounting().Active;

    internal Native.JobAccounting Accounting()
    {
        const int BasicAccountingInformation = 1;
        if (Native.QueryInformationJobObject(handle, BasicAccountingInformation, out Native.JobAccounting info,
                (uint)Marshal.SizeOf<Native.JobAccounting>(), 0) == 0)
            throw new Win32Exception();
        return info;
    }

    internal void Stop(uint exitCode)
    {
        if (Native.TerminateJobObject(handle, exitCode) == 0) throw new Win32Exception();
    }

    internal uint WaitForEmpty()
    {
        var clock = Stopwatch.StartNew();
        var count = Active();
        while (count != 0 && clock.ElapsedMilliseconds < 3000)
        {
            Thread.Sleep(10);
            count = Active();
        }
        return count;
    }

    public void Dispose() => handle.Dispose();
}
