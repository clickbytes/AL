using AL.Runtime.Authorization;
using Modules;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace AL.Runtime.Broker;

// Opt-in, dedicated pipe supplied by the launching supervisor. Never read a
// terminal, a file, or the broker request channel as an administrative input.
[SupportedOSPlatform("windows")]
internal static partial class OwnerPolicyInput
{
    private const int StandardInput = -10;
    private const uint FileTypePipe = 3;

    [LibraryImport("kernel32.dll")]
    private static partial nint GetStdHandle(int id);

    [LibraryImport("kernel32.dll")]
    private static partial uint GetFileType(nint handle);

    [LibraryImport("kernel32.dll")]
    private static partial int PeekNamedPipe(nint handle, nint buffer, uint size,
        nint read, out uint available, nint remaining);

    internal static void Validate()
    {
        if (GetFileType(GetStdHandle(StandardInput)) != FileTypePipe)
            throw new ModuleError("usage");
    }

    internal static async Task RunAsync(BrokerSession session, CancellationToken ct)
    {
        var handle = GetStdHandle(StandardInput);
        session.Policy.Restrict(BrokerPermission.None);
        await Task.Yield();
        using var input = Console.OpenStandardInput();
        try
        {
            await AcknowledgeAsync(session.Generation, "none", ct);
            var buffer = new byte[8];  // "measure" and optional CR
            int count = 0;
            while (!ct.IsCancellationRequested)
            {
                if (PeekNamedPipe(handle, 0, 0, 0, out uint available, 0) == 0) break;
                if (available == 0)
                {
                    await Task.Delay(25, ct);
                    continue;
                }

                // Only this consumer reads from the dedicated pipe.
                int value = input.ReadByte();
                if (value == -1) break;
                if (value != '\n')
                {
                    if (count == buffer.Length || value > 127) break;
                    buffer[count++] = (byte)value;
                    continue;
                }
                if (count > 0 && buffer[count - 1] == '\r') count--;
                string command = System.Text.Encoding.ASCII.GetString(buffer, 0, count);
                count = 0;
                BrokerPermission? allowed = command switch
                {
                    "none" => BrokerPermission.None,
                    "status" => BrokerPermission.Status,
                    "measure" => BrokerPermission.Measure,
                    "both" => BrokerPermission.Status | BrokerPermission.Measure,
                    _ => null
                };
                if (allowed == null) break;
                session.Policy.Restrict(allowed.Value);
                await AcknowledgeAsync(session.Generation, command, ct);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (IOException) { return; }
        catch (TimeoutException) { return; }
        finally
        {
            session.Policy.Restrict(BrokerPermission.None);
        }
        if (!ct.IsCancellationRequested)
        {
            try { await AcknowledgeAsync(session.Generation, "closed", ct); }
            catch (IOException) { }
            catch (TimeoutException) { }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        }
    }

    // Standard handles can be synchronous. Never let a stalled supervisor
    // hold the listener open. Stop reading on the first failed acknowledgment.
    private static Task AcknowledgeAsync(Guid generation, string mode, CancellationToken ct)
    {
        byte[] line = System.Text.Encoding.ASCII.GetBytes($"{generation:D} {mode}\n");
        return Task.Run(() =>
        {
            using var output = Console.OpenStandardOutput();
            output.Write(line);
        }, ct).WaitAsync(TimeSpan.FromSeconds(1), ct);
    }
}
