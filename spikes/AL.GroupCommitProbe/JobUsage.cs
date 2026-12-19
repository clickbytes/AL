using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace AL.PtyProbe;

internal sealed record JobUsage(uint LimitFlags, ulong RawLimit, bool Available,
    uint Returned, int Error, ulong? CurrentBytes, ulong? PeakBytes);

internal static partial class Native
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct CurrentJobMemory
    {
        internal ulong JobMemory, PeakJobMemoryUsed;
    }

    [LibraryImport(Kernel, SetLastError = true)]
    internal static partial int QueryInformationJobObject(SafeFileHandle job, int type,
        out CurrentJobMemory info, uint bytes, out uint returned);
}

internal sealed partial class JobObject
{
    internal JobUsage Sample()
    {
        var limits = Limits();
        // Internal class used by hcsshim. Record unavailability without extrapolating.
        const int jobObjectMemoryUsageInformation = 28;
        var size = (uint)Marshal.SizeOf<Native.CurrentJobMemory>();
        bool success = Native.QueryInformationJobObject(handle, jobObjectMemoryUsageInformation,
            out Native.CurrentJobMemory info, size, out uint returned) != 0;
        int error = success ? 0 : Marshal.GetLastPInvokeError();
        bool available = success && returned == size;
        return new(limits.Flags, limits.JobMemoryLimit, available, returned, error,
            available ? info.JobMemory : null, available ? info.PeakJobMemoryUsed : null);
    }
}
