using System.ComponentModel;
using System.Runtime.InteropServices;

namespace AL.PtyProbe;

internal static partial class MemoryLoad
{
    internal const int ChunkBytes = 8 * 1024 * 1024;
    private const int MaxChunks = 52; // 416 MiB maximum requested.

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        internal uint Size, Load;
        private ulong physical;
        internal ulong AvailablePhysical;
        private ulong pageFile;
        internal ulong AvailableCommit;
        private ulong totalVirtual, availableVirtual, extended;
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial int GlobalMemoryStatusEx(ref MemoryStatus status);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial nint VirtualAlloc(nint address, nuint bytes, uint type, uint protect);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial int VirtualFree(nint address, nuint bytes, uint type);

    internal static ulong CheckHeadroom(bool host = false)
    {
        MemoryStatus status = new() { Size = (uint)Marshal.SizeOf<MemoryStatus>() };
        if (GlobalMemoryStatusEx(ref status) == 0) throw new Win32Exception();
        if (status.Load >= 85 || status.AvailablePhysical < 2UL * 1024 * 1024 * 1024 ||
            (host && status.AvailableCommit < 1024UL * 1024 * 1024))
            throw new InvalidOperationException("Insufficient memory headroom");
        return status.AvailablePhysical;
    }

    internal static void AllocateAndRelease(Action<int, int>? observe)
    {
        const uint ReserveCommit = 0x3000, ReadWrite = 4, Release = 0x8000;
        var blocks = new nint[MaxChunks];
        int successful = 0, error = 0;
        try
        {
            observe?.Invoke(0, 0);
            for (; successful < blocks.Length; successful++)
            {
                CheckHeadroom();
                var address = VirtualAlloc(0, ChunkBytes, ReserveCommit, ReadWrite);
                if (address == 0)
                {
                    error = Marshal.GetLastPInvokeError();
                    observe?.Invoke(successful + 1, error);
                    break;
                }
                blocks[successful] = address;
                for (int i = 0; i < ChunkBytes; i += Environment.SystemPageSize)
                    Marshal.WriteByte(address, i, 1);
                observe?.Invoke(successful + 1, 0);
            }
        }
        finally
        {
            foreach (nint address in blocks)
                if (address != 0 && VirtualFree(address, 0, Release) == 0)
                    throw new Win32Exception();
        }
        // Release memory before formatting and reporting the refusal.
        Console.WriteLine($"AL-MEM:{successful}:{error}:DONE");
    }
}
