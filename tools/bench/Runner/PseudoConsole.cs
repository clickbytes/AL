using System.Collections;
using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace AL.Bench;

/// <summary>A program in a pseudo console of the conpty.dll beside the runner, which is the one that AL uses.</summary>
internal sealed partial class PseudoConsole : IDisposable
{
    private readonly SafeProcessHandle process;
    private nint console;

    private PseudoConsole(nint console, SafeProcessHandle process, FileStream input, FileStream output) =>
        (this.console, this.process, Input, Output) = (console, process, input, output);

    internal FileStream Input { get; }
    internal FileStream Output { get; }

    internal static unsafe PseudoConsole Start(string program, string commandLine, string folder,
        IReadOnlyDictionary<string, string> variables, int columns, int rows)
    {
        if (!CreatePipe(out var childInput, out var input, 0, 0)) throw new Win32Exception();
        if (!CreatePipe(out var output, out var childOutput, 0, 0)) throw new Win32Exception();
        nint console;
        // The console keeps its own handles of the ends that it uses.
        using (childInput)
        using (childOutput)
            Marshal.ThrowExceptionForHR(CreatePseudoConsole(new((short)columns, (short)rows), childInput, childOutput,
                0, out console));

        nuint size = 0;
        InitializeProcThreadAttributeList(0, 1, 0, ref size);
        var attributes = Marshal.AllocHGlobal((nint)size);
        try
        {
            if (!InitializeProcThreadAttributeList(attributes, 1, 0, ref size)) throw new Win32Exception();
            try
            {
                const nuint pseudoConsole = 0x20016;
                const uint extendedStartupInfo = 0x80000, unicodeEnvironment = 0x400;
                if (!UpdateProcThreadAttribute(attributes, 0, pseudoConsole, console, (nuint)nint.Size, 0, 0))
                    throw new Win32Exception();
                // Without handles of its own the program takes those of the pseudo console.
                var startup = new StartupInfo
                {
                    Size = (uint)sizeof(StartupInfo), Flags = 0x100, Attributes = attributes
                };
                fixed (char* command = commandLine + '\0', environment = Block(variables))
                {
                    if (!CreateProcessW(program, command, 0, 0, false, extendedStartupInfo | unicodeEnvironment,
                            (nint)environment, folder, ref startup, out var started))
                        throw new Win32Exception();
                    new SafeWaitHandle(started.Thread, true).Dispose();
                    return new(console, new(started.Process, true), new(input, FileAccess.Write, 1),
                        new(output, FileAccess.Read, 1));
                }
            }
            finally { DeleteProcThreadAttributeList(attributes); }
        }
        finally { Marshal.FreeHGlobal(attributes); }
    }

    /// <summary>Ends the program with its console. The output must still be read until it ends.</summary>
    internal void Close()
    {
        if (console == 0) return;
        ClosePseudoConsole(console);
        console = 0;
        if (WaitForSingleObject(process, 10_000) != 0) TerminateProcess(process, 1);
    }

    public void Dispose()
    {
        Close();
        Input.Dispose();
        Output.Dispose();
        process.Dispose();
    }

    private static string Block(IReadOnlyDictionary<string, string> changes)
    {
        var variables = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (DictionaryEntry entry in Environment.GetEnvironmentVariables())
            variables[(string)entry.Key] = (string?)entry.Value ?? "";
        foreach (var (name, value) in changes)
            variables[name] = value;
        return string.Concat(variables.Select(pair => $"{pair.Key}={pair.Value}\0")) + "\0";
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Size(short width, short height)
    {
        private short width = width, height = height;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct StartupInfo
    {
        internal uint Size;
        private nint reserved, desktop, title;
        private uint x, y, width, height, columns, rows, fill;
        internal uint Flags;
        private ushort show, reservedSize;
        private nint reservedData, input, output, error;
        internal nint Attributes;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInfo
    {
        internal nint Process, Thread;
        private uint processId, threadId;
    }

    [LibraryImport("conpty.dll", EntryPoint = "ConptyCreatePseudoConsole")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.ApplicationDirectory)]
    private static partial int CreatePseudoConsole(Size size, SafeFileHandle input, SafeFileHandle output,
        uint flags, out nint console);

    [LibraryImport("conpty.dll", EntryPoint = "ConptyClosePseudoConsole")]
    [DefaultDllImportSearchPaths(DllImportSearchPath.ApplicationDirectory)]
    private static partial void ClosePseudoConsole(nint console);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CreatePipe(out SafeFileHandle read, out SafeFileHandle write, nint attributes,
        uint size);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool InitializeProcThreadAttributeList(nint list, int count, uint flags, ref nuint size);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UpdateProcThreadAttribute(nint list, uint flags, nuint attribute, nint value,
        nuint size, nint previous, nint returned);

    [LibraryImport("kernel32.dll")]
    private static partial void DeleteProcThreadAttributeList(nint list);

    [LibraryImport("kernel32.dll", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static unsafe partial bool CreateProcessW(string application, char* commandLine, nint processAttributes,
        nint threadAttributes, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint flags, nint environment,
        string directory, ref StartupInfo startup, out ProcessInfo info);

    [LibraryImport("kernel32.dll")]
    private static partial uint WaitForSingleObject(SafeProcessHandle process, uint milliseconds);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool TerminateProcess(SafeProcessHandle process, uint exitCode);
}
