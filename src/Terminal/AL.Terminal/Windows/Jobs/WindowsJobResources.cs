using System.Runtime.InteropServices;
using AL.Session.Contracts;
using Microsoft.Win32.SafeHandles;

namespace AL.Terminal;

internal sealed class WindowsJobResources
{
    private readonly SafeFileHandle job;
    private readonly LimitOrigin origin;
    // An extension may lower what its package declared. It may not raise it.
    private readonly TerminalJobLimits? ceiling;
    private TerminalJobLimits requested;

    /// <param name="extensionLimits">What the package of an extension declared.</param>
    /// <param name="accountLimits">The limits of an agent account. Only terminals of an account have them.</param>
    internal WindowsJobResources(SafeFileHandle job, TerminalJobLimits? extensionLimits,
        TerminalJobLimits? accountLimits)
    {
        this.job = job;
        ceiling = extensionLimits;
        origin = extensionLimits is not null ? LimitOrigin.Extension
            : accountLimits is not null ? LimitOrigin.Agent : LimitOrigin.None;
        requested = extensionLimits ?? accountLimits ?? TerminalJobLimits.None;
    }

    internal bool TrySetLimits(TerminalJobLimits limits)
    {
        if (!limits.IsValid() || ceiling is { } most && !(limits.CpuBasisPoints <= most.CpuBasisPoints &&
                limits.MemoryBytes <= most.MemoryBytes && limits.Processes <= most.Processes)) return false;
        if (!ShellProcess.SetLimits(job, limits))
        {
            // Windows takes the CPU limit apart from the other two, which can be in force already.
            ShellProcess.SetLimits(job, requested);
            return false;
        }
        requested = limits;
        return true;
    }

    /// <summary>Also asked while the job closes, and then not known.</summary>
    internal int? ReadProcessCount()
    {
        try { return ReadAccounting().Active is { State: ResourceReadingState.Known } active ? active.Value : null; }
        catch (ObjectDisposedException) { return null; }
    }

    internal TerminalResourceSnapshot Read(bool available)
    {
        ResourceReading<int> cpu = Unknown<int>(), processes = Unknown<int>(), active = Unknown<int>();
        ResourceReading<ulong> memory = Unknown<ulong>(), peak = Unknown<ulong>();
        ResourceReading<long> time = Unknown<long>();
        if (available)
        {
            cpu = ReadCpuLimit();
            (memory, processes, peak) = ReadExtendedLimits();
            (time, active) = ReadAccounting();
        }
        return new TerminalResourceSnapshot(
            Requested(requested.CpuBasisPoints), Requested(requested.MemoryBytes), Requested(requested.Processes),
            cpu, memory, processes,
            // QueryInformationJobObject with our handle describes this job. An ancestor may impose tighter limits.
            Unknown<int>(), Unknown<ulong>(), Unknown<int>(), time, peak, active, origin, ceiling)
        {
            CurrentJobCommitBytes = available ? ReadCurrentCommit() : default
        };
    }

    private ResourceReading<ulong> ReadCurrentCommit()
    {
        uint size = (uint)Marshal.SizeOf<Native.JobMemoryUsage>();
        int read = Native.QueryInformationJobObject(job, Native.JobMemoryUsageInformation,
            out Native.JobMemoryUsage usage, size, out uint returned);
        if (read == 0) return Failed<ulong>(Marshal.GetLastPInvokeError());
        return returned == size ? Known(usage.JobCommit) : Unknown<ulong>();
    }

    private ResourceReading<int> ReadCpuLimit()
    {
        int read = Native.QueryInformationJobObject(job, Native.JobCpuRateControlInformation,
            out Native.JobCpuRate cpu, (uint)Marshal.SizeOf<Native.JobCpuRate>(), 0);
        if (read == 0) return Failed<int>(Marshal.GetLastPInvokeError());
        const uint hardCap = Native.JobCpuEnable | Native.JobCpuHardCap;
        if ((cpu.Flags & hardCap) != hardCap) return Unconfigured<int>();
        return cpu.Rate is > 0 and <= 10_000 ? Known((int)cpu.Rate) : Unknown<int>();
    }

    private (ResourceReading<ulong> Memory, ResourceReading<int> Processes, ResourceReading<ulong> Peak) ReadExtendedLimits()
    {
        int read = Native.QueryInformationJobObject(job, Native.JobExtendedLimitInformation,
            out Native.JobLimits limits, (uint)Marshal.SizeOf<Native.JobLimits>(), 0);
        if (read == 0)
        {
            var error = Marshal.GetLastPInvokeError();
            return (Failed<ulong>(error), Failed<int>(error), Failed<ulong>(error));
        }
        var memory = (limits.Flags & Native.JobLimitMemory) != 0 ? Known((ulong)limits.JobMemoryLimit) : Unconfigured<ulong>();
        var processes = (limits.Flags & Native.JobLimitActiveProcess) != 0
            ? ReadProcessCount(limits.ActiveProcessLimit) : Unconfigured<int>();
        return (memory, processes, Known((ulong)limits.PeakJobMemory));
    }

    private (ResourceReading<long> Time, ResourceReading<int> Active) ReadAccounting()
    {
        int read = Native.QueryInformationJobObject(job, Native.JobBasicAccountingInformation,
            out Native.JobAccounting usage, (uint)Marshal.SizeOf<Native.JobAccounting>(), 0);
        if (read == 0)
        {
            var error = Marshal.GetLastPInvokeError();
            return (Failed<long>(error), Failed<int>(error));
        }
        var time = usage.TotalUserTime >= 0 && usage.TotalKernelTime >= 0 &&
            usage.TotalUserTime <= long.MaxValue - usage.TotalKernelTime
            ? Known(usage.TotalUserTime + usage.TotalKernelTime) : Unknown<long>();
        return (time, ReadProcessCount(usage.ActiveProcesses));
    }

    private static ResourceReading<T> Requested<T>(T? value) where T : struct =>
        value is { } limit ? Known(limit) : Unconfigured<T>();
    private static ResourceReading<int> ReadProcessCount(uint count) => count <= int.MaxValue ? Known((int)count) : Unknown<int>();

    private static ResourceReading<T> Known<T>(T value) where T : struct => ResourceReading<T>.Known(value);

    private static ResourceReading<T> Unknown<T>() where T : struct => new(ResourceReadingState.Unknown, null);

    private static ResourceReading<T> Unconfigured<T>() where T : struct => new(ResourceReadingState.Unconfigured, null);

    private static ResourceReading<T> Failed<T>(int error) where T : struct =>
        error is 50 or 120 ? ResourceReading<T>.Unsupported : Unknown<T>();
}
