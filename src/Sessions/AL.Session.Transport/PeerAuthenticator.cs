using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace AL.Session.Transport;

internal sealed partial class PeerAuthenticator(int session, string directory, ImagePins pins)
{
    [LibraryImport("kernel32.dll")]
    private static partial int GetNamedPipeClientProcessId(SafePipeHandle pipe, out uint pid);

    [LibraryImport("kernel32.dll")]
    private static partial int GetNamedPipeServerProcessId(SafePipeHandle pipe, out uint pid);

    private static bool ConfirmedExit(Process peer)
    {
        try { return peer.HasExited; }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException) { return false; }
    }

    internal Process Authenticate(PipeStream pipe)
    {
        bool server = pipe is NamedPipeServerStream;
        uint pid;
        int ok = server
            ? GetNamedPipeClientProcessId(pipe.SafePipeHandle, out pid)
            : GetNamedPipeServerProcessId(pipe.SafePipeHandle, out pid);
        if (ok == 0 || pid is 0 or > int.MaxValue) throw new UnauthorizedAccessException("unknown_peer");
        Process? peer = null;
        try
        {
            try { peer = Process.GetProcessById((int)pid); }
            catch (ArgumentException) when (!server)
            {
                // A server PID returned by the pipe is already gone. No identity
                // has been accepted. The client can repeat a fresh handshake.
                throw new IOException("owner_exited");
            }
            // The handle also pins the process object while its image and session are inspected.
            string image = PeerImage.PathOf(peer.SafeHandle);
            string file = Path.GetFileName(image);
            bool allowed = server
                ? file is "AL.Desktop.exe" or "AL.Desktop.Next.exe" or "AL.SessionProbe.exe" || pins.IsRuntimeClient(file)
                : file == Installation.Host;
            if (allowed && peer.SessionId == session && !peer.HasExited &&
                PeerImage.Is(image, Path.Combine(directory, file)))
            {
                pins.Verify(file);
                if (!peer.HasExited)
                {
                    var verified = peer;
                    peer = null;
                    return verified;
                }
            }
            if (!server && peer.HasExited) throw new IOException("owner_exited");
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or ArgumentException)
        {
            if (!server && peer is not null && ConfirmedExit(peer)) throw new IOException("owner_exited", ex);
        }
        finally { peer?.Dispose(); }
        throw new UnauthorizedAccessException("unknown_peer");
    }
}
