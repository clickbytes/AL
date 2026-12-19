using Microsoft.Win32.SafeHandles;
using Modules;
using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;

namespace AL.Runtime.Broker;

[SupportedOSPlatform("windows")]
internal sealed partial class Endpoint
{
    internal const PipeOptions Options = PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly;
    internal string Name { get; }
    internal string StatusName => Name + "-status";
    internal Guid Instance { get; }
    internal string Executable { get; }
    private readonly int session;

    internal Endpoint(Guid instance)
    {
        Instance = instance;
        using var identity = WindowsIdentity.GetCurrent();
        using var self = Process.GetCurrentProcess();
        session = self.SessionId;
        Name = $"AL-R01-{identity.User!.Value}-{session}-{instance:N}";
        Executable = Environment.ProcessPath ?? throw new ModuleError("apphost_required");
        if (string.Equals(Path.GetFileName(Executable), "dotnet.exe", StringComparison.OrdinalIgnoreCase))
            throw new ModuleError("apphost_required");
    }

    [LibraryImport("kernel32.dll")]
    private static partial int GetNamedPipeClientProcessId(SafePipeHandle pipe, out uint pid);

    [LibraryImport("kernel32.dll")]
    private static partial int GetNamedPipeServerProcessId(SafePipeHandle pipe, out uint pid);

    internal Process Authenticate(PipeStream pipe)
    {
        uint pid;
        int ok = pipe is NamedPipeServerStream
            ? GetNamedPipeClientProcessId(pipe.SafePipeHandle, out pid)
            : GetNamedPipeServerProcessId(pipe.SafePipeHandle, out pid);
        if (ok == 0 || pid is 0 or > int.MaxValue) throw new ModuleError("unknown_peer");
        Process? peer = null;
        try
        {
            peer = Process.GetProcessById((int)pid);
            // Pin the process object while inspecting its live image and session.
            _ = peer.SafeHandle;
            if (peer.SessionId == session && !peer.HasExited &&
                string.Equals(peer.MainModule?.FileName, Executable, StringComparison.OrdinalIgnoreCase))
            {
                var verified = peer;
                peer = null; // ownership passes to the caller
                return verified;
            }
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or ArgumentException) { }
        finally { peer?.Dispose(); }
        throw new ModuleError("unknown_peer");
    }
}
