using System.ComponentModel;
using System.IO.Pipes;
using System.Runtime.InteropServices;

namespace AL.Terminal;

internal sealed record ConsoleInputPipe(NamedPipeClientStream Reader, NamedPipeServerStream Writer)
{
    internal static ConsoleInputPipe Open()
    {
        string name = "AL.ConPTY." + Guid.NewGuid().ToString("N");
        var writer = new NamedPipeServerStream(name, PipeDirection.Out, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly | PipeOptions.FirstPipeInstance,
            inBufferSize: 0, outBufferSize: 4096);
        try
        {
            // ConPTY requires a synchronous input handle. Only the server writes asynchronously.
            var reader = new NamedPipeClientStream(".", name, PipeDirection.In, PipeOptions.CurrentUserOnly);
            try
            {
                reader.Connect(1000);
                writer.WaitForConnection();
                if (Native.GetNamedPipeClientProcessId(writer.SafePipeHandle, out uint readerPid) == 0 ||
                    Native.GetNamedPipeServerProcessId(reader.SafePipeHandle, out uint writerPid) == 0)
                    throw new Win32Exception(Marshal.GetLastPInvokeError(), "Could not identify the ConPTY input pipe.");
                if (readerPid != (uint)Environment.ProcessId || writerPid != (uint)Environment.ProcessId)
                    throw new UnauthorizedAccessException("Unexpected ConPTY input pipe peer.");
                return new(reader, writer);
            }
            catch
            {
                reader.Dispose();
                throw;
            }
        }
        catch
        {
            writer.Dispose();
            throw;
        }
    }
}
