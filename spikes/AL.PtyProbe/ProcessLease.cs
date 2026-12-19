using System.ComponentModel;
using Microsoft.Win32.SafeHandles;

namespace AL.PtyProbe;

// Never terminate by PID. Descendants can only be queried and waited on.
internal sealed class ProcessLease(SafeProcessHandle handle, uint pid) : IDisposable
{
    internal SafeProcessHandle Handle => handle;
    internal uint Pid => pid;
    internal long CreatedFileTime => Native.GetProcessTimes(handle, out var created, out _, out _, out _) != 0
        ? created : throw new Win32Exception();

    internal static ProcessLease Observe(uint pid)
    {
        const uint QueryLimitedInformation = 0x1000, Synchronize = 0x100000;
        var opened = Native.OpenProcess(QueryLimitedInformation | Synchronize, 0, pid);
        if (opened.IsInvalid) throw new Win32Exception();
        return new(opened, pid);
    }

    internal bool Exited(uint timeoutMs) => Native.WaitForSingleObject(handle, timeoutMs) switch
    {
        0 => true,
        258 => false,
        _ => throw new Win32Exception()
    };

    // The operation must use this same handle. Never reopen a process by PID after checking.
    internal bool TryOperate(uint expectedPid, long expectedCreation, Action operation) =>
        ProcessGuard.TryOperate(expectedPid, expectedCreation, Pid, CreatedFileTime, Exited(0), operation);

    internal uint WaitForExit()
    {
        if (!Exited(5000)) throw new TimeoutException($"PID {Pid} did not exit");
        if (Native.GetExitCodeProcess(handle, out uint code) == 0) throw new Win32Exception();
        return code;
    }

    public void Dispose() => handle.Dispose();
}
