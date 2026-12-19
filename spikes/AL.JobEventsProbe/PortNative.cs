using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace AL.PtyProbe;

internal static partial class Native
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct PortBinding
    {
        internal nuint CompletionKey;
        internal nint CompletionPort;
    }

    [LibraryImport(Kernel, SetLastError = true)]
    internal static partial SafeFileHandle CreateIoCompletionPort(nint file, nint existing,
        nuint key, uint concurrency);

    [LibraryImport(Kernel, SetLastError = true)]
    internal static partial int SetInformationJobObject(SafeFileHandle job, int type,
        ref PortBinding info, uint bytes);

    [LibraryImport(Kernel, SetLastError = true)]
    internal static partial int GetQueuedCompletionStatus(SafeFileHandle port, out uint message,
        out nuint key, out nuint processValue, uint milliseconds);
}
