using System.ComponentModel;
using System.Runtime.InteropServices;
using AL.Session.Transport;
using Microsoft.Win32.SafeHandles;

namespace AL.Session.Client;

internal static partial class HostLauncher
{
    internal static unsafe void Start(Installation setup)
    {
        const uint createNoWindow = 0x08000000;
        var path = setup.VerifiedHostPath();
        var command = $"\"{path}\"\0".ToCharArray();
        StartupInfo startup = new() { Size = (uint)sizeof(StartupInfo) };
        fixed (char* buffer = command)
        {
            // The owner can outlive every client. In particular it must never keep
            // a calling shell's redirected standard handles open.
            if (CreateProcessW(path, buffer, 0, 0, 0, createNoWindow, 0,
                               AppContext.BaseDirectory, ref startup, out var info) == 0)
                throw new Win32Exception(Marshal.GetLastPInvokeError());
            using var process = new SafeProcessHandle(info.Process, true);
            using var thread = new SafeWaitHandle(info.Thread, true);
        }
    }

    [LibraryImport("kernel32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static unsafe partial int CreateProcessW(string application, char* commandLine,
        nint processAttributes, nint threadAttributes, int inheritHandles, uint flags,
        nint environment, string directory, ref StartupInfo startup, out ProcessInfo info);

    [StructLayout(LayoutKind.Sequential)]
    private struct StartupInfo
    {
        internal uint Size;
        private nint reserved, desktop, title;
        private uint x, y, width, height, columns, rows, fill, flags;
        private ushort show, reservedSize;
        private nint reservedData, input, output, error;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInfo
    {
        internal nint Process, Thread;
        private uint processId, threadId;
    }
}
