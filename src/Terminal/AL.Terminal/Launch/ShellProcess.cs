using System.ComponentModel;
using System.Runtime.InteropServices;
using AL.Session.Contracts;
using Microsoft.Win32.SafeHandles;

namespace AL.Terminal;

internal readonly record struct CappedJobLimits(int CpuBasisPoints, ulong MemoryBytes, int Processes);

internal static class ShellProcess
{
    internal const int DefaultCpuBasisPoints = TerminalResourceSnapshot.DefaultCpuBasisPoints;
    private const ulong ExtensionMemoryMax = 384UL << 20;
    private const int ExtensionProcessMax = 2;

    private static string WorkingDirectory()
    {
        if (Guid.TryParse(Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE"), out var instance)
            && instance != Guid.Empty)
            return AppContext.BaseDirectory;
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Directory.Exists(home) ? home : Environment.SystemDirectory;
    }

    // Without a block the shell inherits the environment of the host.
    internal static ProcessLaunch PrepareShell(string executable, string arguments, string? workingDirectory = null,
        char[]? environment = null) =>
        new(executable, $"\"{executable}\" {arguments}\0".ToCharArray(), workingDirectory ?? WorkingDirectory(), environment);

    internal static SafeFileHandle CreateJob(TerminalJobLimits limits) =>
        CreateJob(limits.MemoryBytes, limits.Processes, null, limits.CpuBasisPoints);

    internal static CappedJobLimits ValidateCappedJob(int cpuBasisPoints, long memoryBytes, int processes)
    {
        if (cpuBasisPoints is < 1 or > DefaultCpuBasisPoints)
            throw new ArgumentOutOfRangeException(nameof(cpuBasisPoints));
        if (memoryBytes <= 0 || (ulong)memoryBytes > ExtensionMemoryMax)
            throw new ArgumentOutOfRangeException(nameof(memoryBytes));
        if (processes is < 1 or > ExtensionProcessMax)
            throw new ArgumentOutOfRangeException(nameof(processes));
        return new CappedJobLimits(cpuBasisPoints, (ulong)memoryBytes, processes);
    }

    internal static SafeFileHandle CreateCappedJob(CappedJobLimits limits) =>
        CreateJob(limits.MemoryBytes, limits.Processes, limits.CpuBasisPoints, DefaultCpuBasisPoints);

    private static SafeFileHandle CreateJob(ulong memoryBytes, int processes, int? explicitCpuLimit, int defaultCpuLimit)
    {
        var job = Native.CreateJobObjectW(0, 0);
        Native.JobLimits limits = new()
        {
            Flags = Native.JobLimitActiveProcess | Native.JobLimitMemory | Native.JobLimitKillOnClose,
            ActiveProcessLimit = (uint)processes,
            JobMemoryLimit = (nuint)memoryBytes
        };
        if (job.IsInvalid ||
            Native.SetInformationJobObject(job, Native.JobExtendedLimitInformation,
                ref limits, (uint)Marshal.SizeOf<Native.JobLimits>()) == 0 ||
            !(explicitCpuLimit is { } cpu ? SetCpuLimit(job, cpu) : ConfigureCpu(job, defaultCpuLimit)))
        {
            var error = new Win32Exception(Marshal.GetLastPInvokeError(), "Could not configure the shell job.");
            job.Dispose();
            throw error;
        }
        return job;
    }

    private static bool ConfigureCpu(SafeFileHandle job, int basisPoints)
    {
#if AL_MEASURE_UNCAPPED
        // Perf comparison build only. Process count, memory and kill-on-close remain enforced.
        return Guid.TryParse(Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE"), out var id)
            && id != Guid.Empty && File.Exists(Path.Combine(AppContext.BaseDirectory, "AL.SessionProbe.exe"))
            && File.Exists(Path.Combine(AppContext.BaseDirectory, "TerminalFixture.exe"));
#else
        return SetCpuLimit(job, basisPoints);
#endif
    }

    internal static bool SetCpuLimit(SafeFileHandle job, int basisPoints)
    {
        Native.JobCpuRate cpu = new() { Flags = Native.JobCpuEnable | Native.JobCpuHardCap, Rate = (uint)basisPoints };
        return Native.SetInformationJobObject(job, Native.JobCpuRateControlInformation,
            ref cpu, (uint)Marshal.SizeOf<Native.JobCpuRate>()) != 0;
    }

    internal static unsafe (SafeProcessHandle Process, int Id, long Start) Launch(
        ConsoleHandle console, SafeFileHandle job, ProcessLaunch launch, CancellationToken ct, bool verifyMembership)
    {
        const nuint pseudoConsole = 0x20016, jobList = 0x2000D;
        const uint extendedStartupInfo = 0x80000, createSuspended = 4, useStdHandles = 0x100, unicodeEnvironment = 0x400;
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
            fixed (char* buffer = launch.CommandLine, environment = launch.Environment)
            {
                ct.ThrowIfCancellationRequested();
                var flags = extendedStartupInfo | createSuspended | (environment is null ? 0u : unicodeEnvironment);
                if (Native.CreateProcessW(launch.Executable, buffer, 0, 0, 0,
                        flags, (nint)environment, launch.WorkingDirectory,
                        ref startup, out var info) == 0)
                    throw new Win32Exception();
                using var thread = new SafeWaitHandle(info.Thread, true);
                var process = new SafeProcessHandle(info.Process, true);
                try
                {
                    if (verifyMembership)
                    {
                        if (Native.IsProcessInJob(process, job, out int inJob) == 0) throw new Win32Exception();
                        if (inJob == 0) throw new InvalidOperationException("The extension terminal was not assigned to its job.");
                    }
                    if (Native.GetProcessTimes(process, out long started, out _, out _, out _) == 0)
                        throw new Win32Exception();
                    ct.ThrowIfCancellationRequested();
                    uint suspended = Native.ResumeThread(thread);
                    if (suspended == uint.MaxValue)
                        throw new Win32Exception();
                    if (suspended != 1)
                        throw new InvalidOperationException("Unexpected shell suspend count.");
                    return (process, (int)info.Pid, DateTime.FromFileTimeUtc(started).Ticks);
                }
                catch
                {
                    if (verifyMembership) Native.TerminateProcess(process, 1);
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
