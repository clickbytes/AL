using System.ComponentModel;
using System.IO.Pipes;
using System.Runtime.InteropServices;

namespace AL.Terminal;

internal sealed record ConsolePipes(ConsoleHandle Handle, NamedPipeServerStream Input, FileStream Output)
{
    internal static ConsolePipes Open(short columns, short rows)
    {
        ConsoleBackend.Verify();
        var input = ConsoleInputPipe.Open();
        using (input.Reader)
        {
            try
            {
                if (Native.CreatePipe(out var read, out var output, 0, 0) == 0)
                    throw new Win32Exception();
                using (output)
                {
                    try
                    {
                        Marshal.ThrowExceptionForHR(Native.CreatePseudoConsole(new(columns, rows),
                            input.Reader.SafePipeHandle, output, 0, out var value));
                        var console = new ConsoleHandle(value);
                        try
                        {
                            return new(console, input.Writer, new(read, FileAccess.Read, 1));
                        }
                        catch
                        {
                            read.Dispose();
                            console.Dispose();
                            throw;
                        }
                    }
                    catch
                    {
                        read.Dispose();
                        throw;
                    }
                }
            }
            catch
            {
                input.Writer.Dispose();
                throw;
            }
        }
    }
}
