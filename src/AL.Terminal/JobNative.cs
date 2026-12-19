using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace AL.Terminal;

internal static partial class Native
{
    [LibraryImport(Kernel, SetLastError = true)]
    internal static partial SafeFileHandle CreateJobObjectW(nint attributes, nint name);

    [LibraryImport(Kernel, SetLastError = true)]
    internal static partial int SetInformationJobObject(SafeFileHandle job, int type,
        ref JobLimits limits, uint bytes);


    [LibraryImport(Kernel, SetLastError = true)]
    internal static partial int SetInformationJobObject(SafeFileHandle job, int type,
        ref JobCpuRate limits, uint bytes);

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

}
