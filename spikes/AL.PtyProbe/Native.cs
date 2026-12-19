using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace AL.PtyProbe;

internal static partial class Native
{
    private const string Kernel = "kernel32.dll";

    [LibraryImport(Kernel, SetLastError = true)]
    internal static partial int CreatePipe(out SafeFileHandle read, out SafeFileHandle write,
        nint attributes, uint size);

    [LibraryImport(Kernel)]
    internal static partial int CreatePseudoConsole(Coord size, SafeFileHandle input,
        SafeFileHandle output, uint flags, out nint console);

    [LibraryImport(Kernel)]
    internal static partial int ResizePseudoConsole(ConsoleHandle console, Coord size);

    [LibraryImport(Kernel)]
    internal static partial void ClosePseudoConsole(nint console);

    [LibraryImport(Kernel, SetLastError = true)]
    internal static partial int InitializeProcThreadAttributeList(nint list, int count,
        uint flags, ref nuint bytes);

    [LibraryImport(Kernel, SetLastError = true)]
    internal static partial int UpdateProcThreadAttribute(nint list, uint flags, nuint attribute,
        ConsoleHandle console, nuint size, nint previous, nint returned);

    [LibraryImport(Kernel)]
    internal static partial void DeleteProcThreadAttributeList(nint list);

    [LibraryImport(Kernel, SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    internal static unsafe partial int CreateProcessW(string application, char* commandLine,
        nint processAttributes, nint threadAttributes, int inherit, uint flags,
        nint environment, string directory, ref StartupInfoEx startup, out ProcessInfo info);

    [LibraryImport(Kernel, SetLastError = true)]
    internal static partial uint ResumeThread(SafeWaitHandle thread);

    [LibraryImport(Kernel, SetLastError = true)]
    internal static partial SafeProcessHandle OpenProcess(uint rights, int inherit, uint pid);

    [LibraryImport(Kernel, SetLastError = true)]
    internal static partial int GetProcessTimes(SafeProcessHandle process,
        out long created, out long exited, out long kernel, out long user);

    [LibraryImport(Kernel, SetLastError = true)]
    internal static partial uint WaitForSingleObject(SafeProcessHandle process, uint milliseconds);

    [LibraryImport(Kernel, SetLastError = true)]
    internal static partial int GetExitCodeProcess(SafeProcessHandle process, out uint exitCode);

    [LibraryImport(Kernel, SetLastError = true)]
    internal static partial int TerminateProcess(SafeProcessHandle process, uint exitCode);

    [StructLayout(LayoutKind.Sequential)]
    internal struct StartupInfoEx
    {
        internal uint Size;
        private nint reserved, desktop;
        internal nint Title;
        private uint x, y, width, height, columns, rows, fill;
        internal uint Flags;
        private ushort show, reservedSize;
        private nint reservedData, input, output, error;
        internal nint Attributes;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct ProcessInfo
    {
        internal nint Process, Thread;
        internal uint Pid, Tid;
    }
}

[StructLayout(LayoutKind.Sequential)]
internal readonly struct Coord(short width, short height)
{
    internal readonly short Width = width;
    internal readonly short Height = height;
}

internal sealed class ConsoleHandle : SafeHandleZeroOrMinusOneIsInvalid
{
    internal ConsoleHandle(nint value) : base(true) => SetHandle(value);
    protected override bool ReleaseHandle()
    {
        Native.ClosePseudoConsole(handle);
        return true;
    }
}
