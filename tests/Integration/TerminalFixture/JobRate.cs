using System.Runtime.InteropServices;

namespace TerminalFixture;

internal static partial class JobRate
{
    [StructLayout(LayoutKind.Sequential)]
    private struct CpuRate
    {
        internal uint Flags, Rate;
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial int QueryInformationJobObject(nint job, int type, out CpuRate rate, uint size, nint length);

    internal static int Current()
    {
        if (QueryInformationJobObject(0, 15, out var value, (uint)Marshal.SizeOf<CpuRate>(), 0) == 0)
            return -1;
        if (value.Flags == 0) return 0;
        return value.Flags == 5 ? (int)value.Rate : -2;
    }
}
