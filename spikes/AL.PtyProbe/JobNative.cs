using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace AL.PtyProbe;

internal static partial class Native
{
    [LibraryImport(Kernel, SetLastError = true)]
    internal static partial SafeFileHandle CreateJobObjectW(nint attributes, nint name);

    [LibraryImport(Kernel, SetLastError = true)]
    internal static partial int SetInformationJobObject(SafeFileHandle job, int type,
        ref JobLimits limits, uint bytes);

    [LibraryImport(Kernel, SetLastError = true)]
    internal static partial int QueryInformationJobObject(SafeFileHandle job, int type,
        out JobAccounting info, uint bytes, nint returned);

    [LibraryImport(Kernel, SetLastError = true)]
    internal static partial int SetInformationJobObject(SafeFileHandle job, int type,
        ref JobCpuRate limits, uint bytes);

    [LibraryImport(Kernel, SetLastError = true)]
    internal static partial int QueryInformationJobObject(SafeFileHandle job, int type,
        out JobCpuRate info, uint bytes, nint returned);

    [LibraryImport(Kernel, SetLastError = true)]
    internal static partial int QueryInformationJobObject(SafeFileHandle job, int type,
        out JobLimits info, uint bytes, nint returned);

    [LibraryImport(Kernel, SetLastError = true)]
    internal static partial int AssignProcessToJobObject(SafeFileHandle job, SafeProcessHandle process);

    [LibraryImport(Kernel, SetLastError = true)]
    internal static partial int IsProcessInJob(SafeProcessHandle process, SafeFileHandle job,
        out int member);

    [LibraryImport(Kernel, SetLastError = true)]
    internal static partial int IsProcessInJob(SafeProcessHandle process, nint job, out int member);

    [LibraryImport(Kernel)]
    internal static partial uint GetActiveProcessorCount(ushort group);

    [LibraryImport(Kernel, SetLastError = true)]
    internal static partial int TerminateJobObject(SafeFileHandle job, uint exitCode);

    [LibraryImport(Kernel, SetLastError = true)]
    internal static partial int DuplicateHandle(nint sourceProcess, SafeFileHandle original,
        nint targetProcess, out SafeFileHandle duplicate, uint desiredAccess, int inherit, uint options);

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
        internal long User, Kernel;
        private long periodUser, periodKernel;
        private uint faults, total;
        internal uint Active;
        private uint terminated;
    }
}
