using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace AL.Terminal;

internal static partial class Native
{
    internal const int JobBasicAccountingInformation = 1;
    internal const int JobBasicProcessIdList = 3;
    internal const int JobExtendedLimitInformation = 9;
    internal const int JobCpuRateControlInformation = 15;
    internal const int JobMemoryUsageInformation = 28;
    internal const uint JobLimitActiveProcess = 8, JobLimitMemory = 0x200, JobLimitKillOnClose = 0x2000;
    internal const uint JobCpuEnable = 1, JobCpuHardCap = 4;
    internal const uint ProcessSynchronize = 0x100000, ProcessQueryLimited = 0x1000;
    internal const int ErrorMoreData = 234;

    [LibraryImport(Kernel, SetLastError = true)]
    internal static partial SafeProcessHandle OpenProcess(uint access, int inherit, uint id);

    [LibraryImport(Kernel, SetLastError = true)]
    internal static partial SafeFileHandle CreateJobObjectW(nint attributes, nint name);

    [LibraryImport(Kernel, SetLastError = true)]
    internal static partial int TerminateJobObject(SafeFileHandle job, uint exitCode);

    [LibraryImport(Kernel, SetLastError = true)]
    internal static partial int SetInformationJobObject(SafeFileHandle job, int type,
        ref JobLimits limits, uint bytes);

    [LibraryImport(Kernel, SetLastError = true)]
    internal static partial int SetInformationJobObject(SafeFileHandle job, int type,
        ref JobCpuRate limits, uint bytes);

    [LibraryImport(Kernel, SetLastError = true)]
    internal static partial int QueryInformationJobObject(SafeFileHandle job, int type,
        out JobLimits limits, uint bytes, nint returnedBytes);

    [LibraryImport(Kernel, SetLastError = true)]
    internal static partial int QueryInformationJobObject(SafeFileHandle job, int type,
        [Out] nuint[] processIds, uint bytes, nint returnedBytes);

    [LibraryImport(Kernel, SetLastError = true)]
    internal static partial int QueryInformationJobObject(SafeFileHandle job, int type,
        out JobCpuRate limits, uint bytes, nint returnedBytes);

    [LibraryImport(Kernel, SetLastError = true)]
    internal static partial int QueryInformationJobObject(SafeFileHandle job, int type,
        out JobAccounting usage, uint bytes, nint returnedBytes);

    [LibraryImport(Kernel, SetLastError = true)]
    internal static partial int QueryInformationJobObject(SafeFileHandle job, int type,
        out JobMemoryUsage usage, uint bytes, out uint returnedBytes);

    [StructLayout(LayoutKind.Sequential)]
    internal struct JobMemoryUsage
    {
        internal ulong JobCommit;
        private ulong peakJobCommit;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct JobLimits
    {
        private long processTime, jobTime;
        internal uint Flags;
        private nuint minWorkingSet, maxWorkingSet;
        internal uint ActiveProcessLimit;
        private nuint affinity;
        private uint priority, scheduling;
        private ulong readCount, writeCount, otherCount, readBytes, writeBytes, otherBytes;
        private nuint processMemoryLimit;
        internal nuint JobMemoryLimit;
        private nuint peakProcessMemory;
        internal nuint PeakJobMemory;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct JobCpuRate
    {
        internal uint Flags, Rate;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct JobAccounting
    {
        internal long TotalUserTime, TotalKernelTime;
        private long periodUserTime, periodKernelTime;
        private uint pageFaultCount, totalProcesses;
        internal uint ActiveProcesses;
        private uint terminatedProcesses;
    }
}
