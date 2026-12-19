using System.ComponentModel;
using System.Runtime.InteropServices;

namespace AL.PtyProbe;

internal static partial class PageMap
{
    // One VirtualQuery span must cover the entire 8 MiB target, not just its first page.
    internal static char TargetState(nint origin, nint address, int size)
    {
        nuint bytes = (nuint)Marshal.SizeOf<MemoryBasicInformation>();
        if (VirtualQuery(address, out var span, bytes) != bytes) throw new Win32Exception();
        if (span.AllocationBase != origin || span.Base > address ||
            span.Base + checked((nint)span.RegionSize) < address + size)
            throw new InvalidDataException("Unexpected target page span");
        return span.State switch { 0x1000 => 'C', 0x2000 => 'R', _ => '?' };
    }
}

internal sealed class ReservedArena : IDisposable
{
    private nint origin;
    private bool released;

    internal int Reserve()
    {
        (origin, int error) = MemoryLoad.Allocate(0, AddressSpace.Capacity, reserve: true, commit: false);
        if (origin == 0 && error == 0) throw new InvalidDataException("Missing reservation result");
        return error;
    }

    private nint Target(int attempt)
    {
        if (origin == 0 || released || attempt is < 1 or > AddressSpace.Blocks)
            throw new InvalidOperationException("Request outside reservation");
        return origin + (attempt - 1) * AddressSpace.Step;
    }

    internal char BlockState(int attempt) =>
        PageMap.TargetState(origin, Target(attempt), AddressSpace.Step);

    internal int Commit(int attempt)
    {
        nint target = Target(attempt);
        var (address, error) = MemoryLoad.Allocate(target, AddressSpace.Step, reserve: false, commit: true);
        if (error != 0) return error;
        if (address != target) throw new InvalidDataException("Wrong address");
        for (int i = 0; i < AddressSpace.Step; i += Environment.SystemPageSize)
            Marshal.WriteByte(address, i, 1);
        return 0;
    }

    internal RegionTotals Inspect()
    {
        var totals = new RegionTotals();
        if (origin != 0) PageMap.Measure(origin, AddressSpace.Capacity, released, ref totals);
        return totals;
    }

    internal void Release()
    {
        if (released || origin == 0) return;
        int error = MemoryLoad.Release(origin);
        if (error != 0) throw new Win32Exception(error);
        released = true;
    }

    public void Dispose() => Release();
}
