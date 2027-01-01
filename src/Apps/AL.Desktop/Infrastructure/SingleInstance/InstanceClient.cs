using System.IO.Pipes;
using System.Runtime.InteropServices;
using AL.Session.Transport;

namespace AL.Desktop;

internal enum InstanceAnswer { None, Opened, Refused }

/// <summary>Asks the running process for a window.</summary>
internal static partial class InstanceClient
{
    // Short, so that the caller sees between two tries whether the owner has ended meanwhile.
    private const int ConnectMilliseconds = 200;

    [LibraryImport("user32.dll")]
    private static partial int AllowSetForegroundWindow(int processId);

    /// <param name="patience">How long the owner has to show that it lives.</param>
    /// <param name="starting">How long it has to answer once it has.</param>
    internal static async Task<InstanceAnswer> AskAsync(string name, TimeSpan patience, TimeSpan starting)
    {
        using var limit = new CancellationTokenSource(patience > TimeSpan.Zero ? patience : TimeSpan.Zero);
        try
        {
            using var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, Installation.Options);
            await pipe.ConnectAsync(ConnectMilliseconds, limit.Token).ConfigureAwait(false);
            var owner = new byte[4];
            await pipe.ReadExactlyAsync(owner, limit.Token).ConfigureAwait(false);
            // Its code runs. The window can take longer, for example on a cold start.
            limit.CancelAfter(starting);
            // The person started this process, so it may take the foreground and hands that right on.
            _ = AllowSetForegroundWindow(BitConverter.ToInt32(owner));
            await pipe.WriteAsync(new[] { InstanceListener.OpenWindow }, limit.Token).ConfigureAwait(false);
            var answer = new byte[1];
            await pipe.ReadExactlyAsync(answer, limit.Token).ConfigureAwait(false);
            return answer[0] == InstanceListener.Opened ? InstanceAnswer.Opened : InstanceAnswer.Refused;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or TimeoutException
            or OperationCanceledException)
        {
            return InstanceAnswer.None;
        }
    }
}
