using System.ComponentModel;
using System.Runtime.InteropServices;

namespace AL.PtyProbe;

internal sealed partial class JobObject
{
    private const int ExtendedLimitInformation = 9, CpuRateInformation = 15;
    private const uint KillOnClose = 0x2000, JobMemory = 0x200;
    private const uint Enable = 1, HardCap = 4;

    internal static bool HasAnyJob(ProcessLease process)
    {
        if (Native.IsProcessInJob(process.Handle, 0, out int member) == 0)
            throw new Win32Exception();
        return member != 0;
    }

    private Native.JobLimits Limits()
    {
        if (Native.QueryInformationJobObject(handle, ExtendedLimitInformation, out Native.JobLimits limits,
                (uint)Marshal.SizeOf<Native.JobLimits>(), 0) == 0)
            throw new Win32Exception();
        return limits;
    }

    internal void Apply(uint cpuRate, nuint commitBytes)
    {
        var limits = Limits();
        limits.Flags |= JobMemory;
        limits.JobMemoryLimit = commitBytes;
        Native.JobCpuRate cpu = new() { Flags = Enable | HardCap, Rate = cpuRate };
        if (Native.SetInformationJobObject(handle, ExtendedLimitInformation, ref limits,
                (uint)Marshal.SizeOf<Native.JobLimits>()) == 0 ||
            Native.SetInformationJobObject(handle, CpuRateInformation, ref cpu,
                (uint)Marshal.SizeOf<Native.JobCpuRate>()) == 0)
            throw new Win32Exception();
    }

    internal JobSettings Settings()
    {
        var limits = Limits();
        if (Native.QueryInformationJobObject(handle, CpuRateInformation, out Native.JobCpuRate cpu,
                (uint)Marshal.SizeOf<Native.JobCpuRate>(), 0) == 0)
            throw new Win32Exception();
        return new(limits.ActiveProcessLimit, (limits.Flags & KillOnClose) != 0,
            (limits.Flags & JobMemory) != 0 ? limits.JobMemoryLimit : 0,
            limits.PeakJobMemory, cpu.Rate, cpu.Flags == (Enable | HardCap));
    }
}

internal sealed record JobSettings(uint MaxProcesses, bool KillOnClose, ulong CommitBytes,
    ulong PeakJobMemoryUsed, uint CpuRate, bool HardCap);
