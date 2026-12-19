using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace AL.Terminal;

internal static class ShellProcess
{
    private static string WorkingDirectory()
    {
        if (Guid.TryParse(Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE"), out var instance)
            && instance != Guid.Empty)
            return AppContext.BaseDirectory;
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Directory.Exists(home) ? home : Environment.SystemDirectory;
    }

    internal static SafeFileHandle CreateJob()
    {
        var job = Native.CreateJobObjectW(0, 0);
        const uint activeProcessLimit = 8, jobMemoryLimit = 0x200, killOnClose = 0x2000;
        Native.JobLimits limits = new()
        {
            Flags = activeProcessLimit | jobMemoryLimit | killOnClose,
            ActiveProcessLimit = 2,
            JobMemoryLimit = 384 * 1024 * 1024
        };
        if (job.IsInvalid ||
            Native.SetInformationJobObject(job, 9, ref limits, (uint)Marshal.SizeOf<Native.JobLimits>()) == 0 ||
            !ConfigureCpu(job))
        {
            var error = new Win32Exception(Marshal.GetLastPInvokeError(), "Could not configure the shell job.");
            job.Dispose();
            throw error;
        }
        return job;
    }

    private static bool ConfigureCpu(SafeFileHandle job)
    {
#if AL_MEASURE_UNCAPPED
        // Perf comparison build only. Process count, memory and kill-on-close remain enforced.
        return Guid.TryParse(Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE"), out var id)
            && id != Guid.Empty && File.Exists(Path.Combine(AppContext.BaseDirectory, "AL.SessionProbe.exe"))
            && File.Exists(Path.Combine(AppContext.BaseDirectory, "TerminalFixture.exe"));
#else
        Native.JobCpuRate cpu = new() { Flags = 1 | 4, Rate = 500 };
        return Native.SetInformationJobObject(job, 15, ref cpu, (uint)Marshal.SizeOf<Native.JobCpuRate>()) != 0;
#endif
    }

    internal static unsafe (SafeProcessHandle Process, int Id, long Start) Launch(
        ConsoleHandle console, SafeFileHandle job, string executable, string arguments)
    {
        const nuint pseudoConsole = 0x20016, jobList = 0x2000D;
        const uint extendedStartupInfo = 0x80000, createSuspended = 4, useStdHandles = 0x100;
        nuint bytes = 0;
        Native.InitializeProcThreadAttributeList(0, 2, 0, ref bytes);
        if (bytes == 0)
            throw new Win32Exception();
        var attributes = Marshal.AllocHGlobal(checked((nint)bytes));
        bool initialized = false;
        try
        {
            if (Native.InitializeProcThreadAttributeList(attributes, 2, 0, ref bytes) == 0)
                throw new Win32Exception();
            initialized = true;
            nint jobHandle = job.DangerousGetHandle();
            // The kernel assigns the job at creation, including if this owner dies before resume.
            if (Native.UpdateProcThreadAttribute(attributes, 0, pseudoConsole,
                    console.DangerousGetHandle(), (nuint)IntPtr.Size, 0, 0) == 0 ||
                Native.UpdateProcThreadAttribute(attributes, 0, jobList,
                    (nint)(&jobHandle), (nuint)IntPtr.Size, 0, 0) == 0)
                throw new Win32Exception();
            Native.StartupInfoEx startup = new()
            {
                Size = (uint)sizeof(Native.StartupInfoEx), Attributes = attributes, Flags = useStdHandles
            };
            var command = $"\"{executable}\" {arguments}\0".ToCharArray();
            fixed (char* buffer = command)
            {
                if (Native.CreateProcessW(executable, buffer, 0, 0, 0,
                        extendedStartupInfo | createSuspended, 0, WorkingDirectory(),
                        ref startup, out var info) == 0)
                    throw new Win32Exception();
                using var thread = new SafeWaitHandle(info.Thread, true);
                var process = new SafeProcessHandle(info.Process, true);
                try
                {
                    if (Native.GetProcessTimes(process, out long started, out _, out _, out _) == 0)
                        throw new Win32Exception();
                    uint suspended = Native.ResumeThread(thread);
                    if (suspended == uint.MaxValue)
                        throw new Win32Exception();
                    if (suspended != 1)
                        throw new InvalidOperationException("Unexpected shell suspend count.");
                    return (process, (int)info.Pid, DateTime.FromFileTimeUtc(started).Ticks);
                }
                catch
                {
                    process.Dispose();
                    throw;
                }
            }
        }
        finally
        {
            if (initialized)
                Native.DeleteProcThreadAttributeList(attributes);
            Marshal.FreeHGlobal(attributes);
            GC.KeepAlive(console);
            GC.KeepAlive(job);
        }
    }
}
