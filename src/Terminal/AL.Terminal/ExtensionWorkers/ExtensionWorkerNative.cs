using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace AL.Terminal;

internal static partial class Native
{
    [LibraryImport(Kernel, SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    internal static partial SafeFileHandle CreateFileW(string file, uint access, uint share,
        ref FileSecurityAttributes security, uint disposition, uint flags, nint template);

    [LibraryImport(Kernel, SetLastError = true)]
    internal static partial int IsProcessInJob(SafeProcessHandle process, SafeFileHandle job, out int inJob);

    [LibraryImport(Kernel, SetLastError = true)]
    internal static partial int TerminateProcess(SafeProcessHandle process, uint exitCode);

    [StructLayout(LayoutKind.Sequential)]
    internal struct FileSecurityAttributes
    {
        internal uint Length;
        internal nint SecurityDescriptor;
        internal int InheritHandle;
    }
}
