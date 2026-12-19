using Modules;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace AL.Runtime.Broker;

[SupportedOSPlatform("windows")]
internal static partial class OwnerProcess
{
    [StructLayout(LayoutKind.Sequential)]
    private struct Startup
    {
        public uint Size;
        public nint Reserved, Desktop, Title;
        public uint X, Y, Width, Height, Columns, Rows, Attributes, Flags;
        public ushort Show, ReservedSize;
        public nint ReservedData, Input, Output, Error;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Child
    {
        public nint Process, Thread;
        public uint Pid, Tid;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateProcessW", StringMarshalling = StringMarshalling.Utf16)]
    private static unsafe partial int CreateProcess(string application, char* commandLine,
        nint processAttributes, nint threadAttributes, int inheritHandles, uint flags,
        nint environment, nint directory, in Startup startup, out Child child);

    [LibraryImport("kernel32.dll")]
    private static partial int CloseHandle(nint handle);

    internal static unsafe void Start(Endpoint endpoint)
    {
        const uint CreateNoWindow = 0x08000000;
        var startup = new Startup { Size = (uint)sizeof(Startup) };
        // Process.Start with redirection can pass inherited copies of the CLI's
        // standard handles to the owner, delaying EOF for the original caller.
        // No shell, no user-provided arguments, no inherited handles.
        var command = $"\"{endpoint.Executable}\" serve {endpoint.Instance:D}\0".ToCharArray();
        fixed (char* buffer = command)
        {
            if (CreateProcess(endpoint.Executable, buffer, 0, 0, 0, CreateNoWindow, 0, 0,
                in startup, out var child) == 0) throw new ModuleError("start_failed");
            CloseHandle(child.Thread);
            CloseHandle(child.Process);
        }
    }
}
