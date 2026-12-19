using System.ComponentModel;
using System.Runtime.InteropServices;

namespace AL.PtyProbe;

internal sealed partial class MemoryDiagnostic
{
    internal static ulong PrivateBytes(ProcessLease process) => ReadPrivate(process);
}

internal static partial class MemoryLoad
{
    // Called synchronously in the first refusal callback while the original blocks are held.
    internal static void Retry(int mib)
    {
        if (mib is not (2 or 8)) throw new ArgumentOutOfRangeException(nameof(mib));
        CheckHeadroom();
        using var self = ProcessLease.Observe((uint)Environment.ProcessId);
        int size = mib * 1024 * 1024;
        ulong before = MemoryDiagnostic.PrivateBytes(self);
        const uint ReserveCommit = 0x3000, ReadWrite = 4, Release = 0x8000;
        var address = VirtualAlloc(0, (nuint)size, ReserveCommit, ReadWrite);
        int error = address == 0 ? Marshal.GetLastPInvokeError() : 0;
        ulong during;
        try
        {
            if (address != 0)
                for (int i = 0; i < size; i += Environment.SystemPageSize)
                    Marshal.WriteByte(address, i, 1);
            during = MemoryDiagnostic.PrivateBytes(self);
        }
        finally
        {
            if (address != 0 && VirtualFree(address, 0, Release) == 0)
                throw new Win32Exception();
        }
        ulong after = MemoryDiagnostic.PrivateBytes(self);
        Console.WriteLine($"AL-RETRY:{mib}:{(address != 0 ? 1 : 0)}:{error}:{before}:{during}:{after}:END");
    }
}
