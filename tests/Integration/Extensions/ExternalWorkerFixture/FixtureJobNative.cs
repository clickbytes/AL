using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace AL.Terminal;

internal static partial class Native
{
    private const string Kernel = "kernel32.dll";
    internal const int JobBasicProcessIdList = 3;

    [LibraryImport(Kernel, SetLastError = true)]
    internal static partial int QueryInformationJobObject(SafeFileHandle job, int type, out FixtureProcessIds ids,
        uint bytes, nint returnedBytes);

    [StructLayout(LayoutKind.Sequential)]
    internal struct FixtureProcessIds
    {
        internal uint Assigned, Listed;
        internal nuint First, Second;
    }
}
