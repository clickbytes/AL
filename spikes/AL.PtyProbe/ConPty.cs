using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace AL.PtyProbe;

internal sealed class ConPty : IDisposable
{
    private readonly ConsoleHandle console;
    private readonly FileStream writer;
    public Capture Output { get; }
    public byte[] Bytes { get; private set; } = [];

    public ConPty(short width, short height)
    {
        if (Native.CreatePipe(out var input, out var write, 0, 0) == 0) throw new Win32Exception();
        using var inputEnd = input;
        try
        {
            if (Native.CreatePipe(out var read, out var output, 0, 0) == 0) throw new Win32Exception();
            using var outputEnd = output;
            try
            {
                Marshal.ThrowExceptionForHR(Native.CreatePseudoConsole(new(width, height),
                    input, output, 0, out var handle));
                console = new(handle);
                writer = new(write, FileAccess.Write);
                Output = new(read);
            }
            catch
            {
                console?.Dispose();
                read.Dispose();
                throw;
            }
        }
        catch
        {
            write.Dispose();
            throw;
        }
    }

    public ConsoleProcess Launch(string executable, string args) =>
        ConsoleProcess.Launch(console, executable, args, suspended: false);

    public ConsoleProcess LaunchSuspended(string executable, string args) =>
        ConsoleProcess.Launch(console, executable, args, suspended: true);

    public void Send(string input)
    {
        writer.Write(Encoding.UTF8.GetBytes(input));
        writer.Flush();
    }

    public void Resize(short width, short height) =>
        Marshal.ThrowExceptionForHR(Native.ResizePseudoConsole(console, new(width, height)));

    public void Dispose()
    {
        writer.Dispose();
        console.Dispose();
        Bytes = Output.Finish();
    }
}
