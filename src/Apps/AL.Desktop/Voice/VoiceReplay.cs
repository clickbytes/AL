namespace AL.Desktop;

/// <summary>The audio that a failed worker had sent, recognized by a CPU worker in place of the microphone.</summary>
internal static class VoiceReplay
{
    internal static async Task<string> RunAsync(IVoiceWorker worker, ReadOnlyMemory<byte> audio, CancellationToken token)
    {
        using var registration = token.Register(worker.Stop);
        var protocol = worker.Protocol;
        var never = new TaskCompletionSource().Task;
        await protocol.ReadyAsync(VoiceWorker.Provider(VoiceDevice.CPU), never, token);
        token.ThrowIfCancellationRequested();
        protocol.Record();
        // Write and read at once: the worker reports while it reads, and a full pipe would stop both sides.
        var sending = protocol.SendAsync(audio, token);
        while (true)
        {
            var line = await protocol.TakeAsync(token) ?? throw VoiceProtocol.Interrupted();
            if (line.Kind == VoiceMessage.Final)
            {
                await sending;
                return line.Text;
            }
            if (line.Kind is not (VoiceMessage.Level or VoiceMessage.Part or VoiceMessage.Captured))
                throw VoiceProtocol.Interrupted();
        }
    }
}
