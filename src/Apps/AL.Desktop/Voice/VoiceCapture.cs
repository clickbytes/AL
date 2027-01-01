namespace AL.Desktop;

/// <summary>What a recording reports while it runs.</summary>
internal sealed record VoiceFeedback(Action Listening, Action<int> Level, Action<VoicePreview> Preview, Action Captured,
    Action FellBack);

/// <summary>One recording of an armed worker. It keeps the audio as it arrives and remembers how far it came, so that
/// the caller can decide what to do when the worker fails.</summary>
internal sealed class VoiceCapture(IVoiceWorker worker, VoiceSamples samples, VoiceFeedback feedback)
{
    /// <summary>The microphone was released, so the audio is complete.</summary>
    internal bool Captured { get; private set; }
    /// <summary>The worker gave up its device and finishes on the CPU.</summary>
    internal bool FellBack { get; private set; }
    /// <summary>The microphone failed, so a failure says nothing about the device of the worker.</summary>
    internal bool MicrophoneLost { get; private set; }

    /// <returns>The final text. Null when the user's Stop came before the microphone listened.</returns>
    internal async Task<string?> RunAsync(Task stop, CancellationToken token)
    {
        // Never retry after R. A fallback must not start a second microphone session.
        var protocol = worker.Protocol;
        protocol.Record();
        if (!await protocol.ArrivesBeforeAsync(stop, token))
        {
            protocol.Abandon();
            return null;
        }
        var first = await protocol.TakeAsync(token);
        if (first is not { Kind: VoiceMessage.Listening })
        {
            MicrophoneLost = first is { Kind: VoiceMessage.CaptureLost };
            throw new IOException("Check the default microphone and Windows microphone access.");
        }
        feedback.Listening();
        var stopping = false;
        while (true)
        {
            if (!stopping && !await protocol.ArrivesBeforeAsync(stop, token))
            {
                stopping = true;
                // The helper may have just reached its time limit and closed the pipe.
                try { protocol.Stop(); }
                catch (IOException) { }
            }
            var line = await protocol.TakeAsync(token) ?? throw VoiceProtocol.Interrupted();
            switch (line.Kind)
            {
                case VoiceMessage.Samples when !Captured:
                    samples.Add(line.Samples);
                    break;
                case VoiceMessage.Level when !Captured:
                    if (!stopping) feedback.Level((int)line.Value);
                    break;
                case VoiceMessage.Part when !Captured:
                    if (!stopping) feedback.Preview(new((int)line.Value, line.Text));
                    break;
                case VoiceMessage.Fallback when !FellBack:
                    FellBack = true;
                    feedback.FellBack();
                    break;
                case VoiceMessage.Captured when !Captured:
                    Captured = stopping = true;
                    feedback.Captured();
                    break;
                case VoiceMessage.Final when Captured:
                    return line.Text;
                default:
                    MicrophoneLost = line.Kind == VoiceMessage.CaptureLost;
                    throw VoiceProtocol.Interrupted();
            }
        }
    }
}
