using AL.Desktop;

/// <summary>What Ask AL says when the model was not ready or the recording ended early.</summary>
internal static class AskVoiceNoticeChecks
{
    internal static async Task RunAsync()
    {
        var settings = new AskMemory { Voice = new() { Sounds = false } };
        var editor = new AskVoiceChecks.Box { Draft = "typed" };
        var cold = new Source(loading: true);
        var voice = new AskVoice(settings, editor, () => cold, () => false, update => update());
        var pending = voice.RecordAsync(handsFree: false);
        voice.Finish(send: false);
        Check(!await pending && editor.Draft == "typed" &&
            editor.Status == "The speech model is still loading. Hold the key again in a moment.", "a cold model");

        var early = new Source(loading: false);
        voice = new(settings, editor, () => early, () => false, update => update());
        pending = voice.RecordAsync(handsFree: true);
        voice.Finish(send: true);
        Check(!await pending && editor.Draft == "typed first words" && editor.Status == VoiceProcess.EndedEarly,
            "an early end is never sent");
        Console.WriteLine("PASS Ask AL voice notices: a model that is still loading and a recording that ended early");
    }

    private sealed class Source(bool loading) : IVoiceSource
    {
        public string? Notice => loading ? null : VoiceProcess.EndedEarly;

        public async Task<string> RecordAsync(Action listening, Action<int> level, Action<VoicePreview> preview,
            Action captured, Task stop, CancellationToken cancellation)
        {
            if (!loading) listening();
            await stop.WaitAsync(cancellation);
            if (loading) throw new VoiceLoadingException();
            captured();
            return "first words";
        }

        public void Dispose() { }
    }

    private static void Check(bool success, string stage)
    {
        if (!success) throw new InvalidOperationException("Ask AL voice notice: " + stage);
    }
}
