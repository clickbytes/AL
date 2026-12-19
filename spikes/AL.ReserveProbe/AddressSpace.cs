using System.ComponentModel;
using System.Runtime.InteropServices;

namespace AL.PtyProbe;

// Only the child uses these calls, on its own virtual address space.
internal static partial class MemoryLoad
{
    internal static (nint Address, int Error) Allocate(nint at, int size, bool reserve, bool commit)
    {
        const uint Reserve = 0x2000, Commit = 0x1000, ReadWrite = 4;
        CheckHeadroom();
        uint flags = (reserve ? Reserve : 0) | (commit ? Commit : 0);
        nint address = VirtualAlloc(at, (nuint)size, flags, ReadWrite);
        return (address, address == 0 ? Marshal.GetLastPInvokeError() : 0);
    }

    internal static int Release(nint address) =>
        VirtualFree(address, 0, 0x8000) == 0 ? Marshal.GetLastPInvokeError() : 0;
}

internal sealed class AddressSpace(bool singleRange) : IDisposable
{
    internal const int Blocks = 52;
    internal const int Step = MemoryLoad.ChunkBytes;
    internal const int Capacity = Blocks * Step;
    private readonly nint[] bases = new nint[Blocks];
    private int count;
    private bool released;
    internal int Accepted { get; private set; }

    internal int Prepare()
    {
        if (!singleRange) return 0;
        var (address, error) = MemoryLoad.Allocate(0, Capacity, reserve: true, commit: false);
        if (address != 0) bases[count++] = address;
        return error;
    }

    internal int CommitNext()
    {
        if (Accepted >= Blocks || released || (singleRange && count != 1))
            throw new InvalidOperationException("Invalid range");
        nint target = singleRange ? bases[0] + Accepted * Step : 0;
        var (address, error) = MemoryLoad.Allocate(target, Step, reserve: !singleRange, commit: true);
        if (address == 0) return error;
        if (!singleRange) bases[count++] = address;
        if ((singleRange && address != target) || address % Environment.SystemPageSize != 0)
            throw new InvalidDataException("Unexpected allocation address");
        for (int i = 0; i < Step; i += Environment.SystemPageSize)
            Marshal.WriteByte(address, i, 1);
        Accepted++;
        return 0;
    }

    internal RegionTotals Inspect()
    {
        var totals = new RegionTotals();
        for (int i = 0; i < count; i++)
            PageMap.Measure(bases[i], singleRange ? Capacity : Step, released, ref totals);
        return totals;
    }

    internal void ReleaseAll()
    {
        if (released) return;
        int failure = 0;
        for (int i = 0; i < count; i++)
        {
            int error = MemoryLoad.Release(bases[i]);
            if (error != 0) failure = error;
        }
        released = true;
        if (failure != 0) throw new Win32Exception(failure);
    }

    public void Dispose() => ReleaseAll();
}
