using System.ComponentModel;
using System.Runtime.InteropServices;

namespace AL.PtyProbe;

internal struct RegionTotals
{
    internal int Committed, Reserved, Free;
}

internal static partial class PageMap
{
    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryBasicInformation
    {
        internal nint Base, AllocationBase;
        private uint allocationProtect;
        private ushort partition;
        internal nuint RegionSize;
        internal uint State;
        private uint protection, type;
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial nuint VirtualQuery(nint address, out MemoryBasicInformation info, nuint bytes);

    internal static void Measure(nint origin, int size, bool released, ref RegionTotals totals)
    {
        nuint bytes = (nuint)Marshal.SizeOf<MemoryBasicInformation>();
        nint end = origin + size;
        for (nint cursor = origin; cursor < end;)
        {
            if (VirtualQuery(cursor, out var region, bytes) != bytes) throw new Win32Exception();
            nint next = region.Base + checked((nint)region.RegionSize);
            if (next <= cursor || region.Base > cursor || (!released && region.AllocationBase != origin))
                throw new InvalidDataException("Invalid VirtualQuery span or owner");
            if (next > end) next = end;
            int length = checked((int)(next - cursor));
            switch (region.State)
            {
                case 0x1000: totals.Committed += length; break;
                case 0x2000: totals.Reserved += length; break;
                case 0x10000: totals.Free += length; break;
                default: throw new InvalidDataException("Unknown page state");
            }
            cursor = next;
        }
    }
}
