using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace AL.PtyProbe;

internal sealed class ConsoleProcess(ProcessLease process, SafeWaitHandle primaryThread) : IDisposable
{
    public ProcessLease Lease => process;
    public uint Pid => process.Pid;

    public static unsafe ConsoleProcess Launch(ConsoleHandle console, string executable, string args,
        bool suspended)
    {
        const nuint PseudoConsole = 0x20016;
        const uint ExtendedStartupInfoPresent = 0x80000;
        const uint StartfUseStdHandles = 0x100;
        const uint CreateSuspended = 0x4;
        nuint bytes = 0;
        Native.InitializeProcThreadAttributeList(0, 1, 0, ref bytes);
        if (bytes == 0) throw new Win32Exception();
        var attributes = Marshal.AllocHGlobal(checked((nint)bytes));
        bool initialized = false;
        try
        {
            if (Native.InitializeProcThreadAttributeList(attributes, 1, 0, ref bytes) == 0)
                throw new Win32Exception();
            initialized = true;
            if (Native.UpdateProcThreadAttribute(attributes, 0, PseudoConsole,
                    console, (nuint)IntPtr.Size, 0, 0) == 0)
                throw new Win32Exception();

            Native.StartupInfoEx startup = new() {
                Size = (uint)sizeof(Native.StartupInfoEx), Attributes = attributes
            };
            var command = $"\"{executable}\" {args}\0".ToCharArray();
            fixed (char* buffer = command)
            fixed (char* title = "AL probe")
            {
                startup.Title = (nint)title;
                // Null std handles prevent redirected parent pipes from bypassing the PTY.
                startup.Flags = StartfUseStdHandles;
                uint flags = ExtendedStartupInfoPresent | (suspended ? CreateSuspended : 0);
                if (Native.CreateProcessW(executable, buffer, 0, 0, 0, flags,
                        0, AppContext.BaseDirectory, ref startup, out var info) == 0)
                    throw new Win32Exception();
                return new(new(new SafeProcessHandle(info.Process, true), info.Pid),
                    new SafeWaitHandle(info.Thread, true));
            }
        }
        finally
        {
            if (initialized) Native.DeleteProcThreadAttributeList(attributes);
            Marshal.FreeHGlobal(attributes);
            GC.KeepAlive(console);
        }
    }

    internal uint Resume()
    {
        var previous = Native.ResumeThread(primaryThread);
        if (previous == uint.MaxValue) throw new Win32Exception();
        return previous;
    }

    public uint WaitForExit() => process.WaitForExit();

    internal uint Stop(uint code)
    {
        if (Native.TerminateProcess(process.Handle, code) == 0 && !process.Exited(0))
            throw new Win32Exception();
        return WaitForExit();
    }

    public void Dispose()
    {
        using (primaryThread)
        using (process)
        {
            if (!process.Exited(0)) Stop(1);
        }
    }
}
