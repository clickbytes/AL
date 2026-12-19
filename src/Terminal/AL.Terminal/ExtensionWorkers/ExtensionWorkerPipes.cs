using System.ComponentModel;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace AL.Terminal;

internal sealed record ExtensionWorkerPipe(NamedPipeServerStream Parent, NamedPipeClientStream Worker)
{
    internal static ExtensionWorkerPipe Open(PipeDirection parentDirection, PipeDirection workerDirection)
    {
        var name = "AL.ExtensionWorker." + Guid.NewGuid().ToString("N");
        var server = new NamedPipeServerStream(name, parentDirection, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly | PipeOptions.FirstPipeInstance, 4096, 4096);
        try
        {
            var client = new NamedPipeClientStream(".", name, workerDirection, PipeOptions.CurrentUserOnly,
                TokenImpersonationLevel.Identification, HandleInheritability.Inheritable);
            try
            {
                client.Connect(1000);
                server.WaitForConnection();
                if (Native.GetNamedPipeClientProcessId(server.SafePipeHandle, out uint clientPid) == 0 ||
                    Native.GetNamedPipeServerProcessId(client.SafePipeHandle, out uint serverPid) == 0)
                    throw new Win32Exception(Marshal.GetLastPInvokeError(), "Could not identify the worker pipe endpoints.");
                if (clientPid != (uint)Environment.ProcessId || serverPid != (uint)Environment.ProcessId)
                    throw new UnauthorizedAccessException("Unexpected worker pipe peer.");
                return new ExtensionWorkerPipe(server, client);
            }
            catch
            {
                client.Dispose();
                throw;
            }
        }
        catch
        {
            server.Dispose();
            throw;
        }
    }

    internal static SafeFileHandle OpenNull()
    {
        const uint genericWrite = 0x40000000, shareReadWrite = 3, openExisting = 3;
        var security = new Native.FileSecurityAttributes
        {
            Length = (uint)Marshal.SizeOf<Native.FileSecurityAttributes>(),
            InheritHandle = 1
        };
        var file = Native.CreateFileW(@"\\.\NUL", genericWrite, shareReadWrite, ref security, openExisting, 0, 0);
        if (!file.IsInvalid) return file;
        var error = new Win32Exception(Marshal.GetLastPInvokeError(), "Could not open NUL for worker diagnostics.");
        file.Dispose();
        throw error;
    }
}
