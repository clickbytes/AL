using System.Buffers.Binary;
using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace AL.Desktop;

internal sealed record LocalListener(IPAddress Address, int Port, int Pid)
{
    internal string Endpoint => Address.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6
        ? $"[{Address}]:{Port}" : $"{Address}:{Port}";
    internal string? BrowserUrl => Address.Equals(IPAddress.Any) || Address.Equals(IPAddress.IPv6Any) ||
        IPAddress.IsLoopback(Address) ? $"http://{(Address.Equals(IPAddress.Any) ? "127.0.0.1:" + Port :
            Address.Equals(IPAddress.IPv6Any) ? "[::1]:" + Port : Endpoint)}/" : null;
}

/// <summary>Read only the local TCP listener tables. No connections or port probes.</summary>
internal static partial class LocalListeners
{
    [LibraryImport("iphlpapi.dll")]
    private static unsafe partial uint GetExtendedTcpTable(byte* table, ref uint size, int sort, int family, int kind, uint reserved);

    internal static LocalListener[] Read() => [.. Table(false).Concat(Table(true)).OrderBy(x => x.Port)];

    private static unsafe LocalListener[] Table(bool ipv6)
    {
        uint size = 0;
        for (var attempt = 0; attempt < 4; attempt++)
        {
            if (size > 16 * 1024 * 1024) throw new IOException("The local TCP table is too large.");
            var buffer = new byte[size];
            fixed (byte* table = buffer)
            {
                var status = GetExtendedTcpTable(table, ref size, 0, ipv6 ? 23 : 2, 3, 0);
                if (status == 122) continue;
                if (ipv6 && status is 50 or 2) return [];
                if (status != 0) throw new Win32Exception((int)status);
                return Decode(buffer, ipv6);
            }
        }
        throw new IOException("The TCP table changed during refresh. Try again.");
    }

    internal static LocalListener[] Decode(ReadOnlySpan<byte> table, bool ipv6)
    {
        var rowSize = ipv6 ? 56 : 24;
        var count = BinaryPrimitives.ReadUInt32LittleEndian(table);
        if (count > (table.Length - 4) / rowSize) throw new IOException("Incomplete TCP table.");
        var result = new LocalListener[count];
        for (var i = 0; i < count; i++)
        {
            var row = table.Slice(4 + i * rowSize, rowSize);
            var addr = ipv6 ? new IPAddress(row[..16], BinaryPrimitives.ReadUInt32LittleEndian(row[16..]))
                : new IPAddress(row[4..8]);
            var port = BinaryPrimitives.ReadUInt16BigEndian(row[(ipv6 ? 20 : 8)..]);
            result[i] = new(addr, port, BinaryPrimitives.ReadInt32LittleEndian(row[^4..]));
        }
        return result;
    }
}

/// <summary>Use the Windows process snapshot for display and navigation, never as authority to write to a terminal.</summary>
internal static partial class ListenerProcesses
{
    [LibraryImport("kernel32.dll")]
    private static partial SafeFileHandle CreateToolhelp32Snapshot(uint flags, uint pid);
    [LibraryImport("kernel32.dll", EntryPoint = "Process32FirstW")]
    private static unsafe partial int First(SafeFileHandle snapshot, byte* entry);
    [LibraryImport("kernel32.dll", EntryPoint = "Process32NextW")]
    private static unsafe partial int Next(SafeFileHandle snapshot, byte* entry);

    internal static unsafe Dictionary<int, int> Parents()
    {
        using var snapshot = CreateToolhelp32Snapshot(2, 0);
        var map = new Dictionary<int, int>();
        if (snapshot.IsInvalid) return map;
        // PROCESSENTRY32W has a pointer-sized heap ID and a fixed 260-character executable name.
        var size = IntPtr.Size == 8 ? 568 : 556;
        byte* entry = stackalloc byte[size];
        *(int*)entry = size;
        for (var ok = First(snapshot, entry); ok != 0; ok = Next(snapshot, entry))
            map[*(int*)(entry + 8)] = *(int*)(entry + (IntPtr.Size == 8 ? 32 : 24));
        return map;
    }

    internal static int? Owner(int pid, IReadOnlyDictionary<int, int> parents, HashSet<int> terminals)
    {
        for (var step = 0; step < 64 && pid > 0; step++)
        {
            if (terminals.Contains(pid)) return pid;
            if (!parents.TryGetValue(pid, out pid)) break;
        }
        return null;
    }

    internal static string Name(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return process.ProcessName;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception) { return "Unknown"; }
    }
}
