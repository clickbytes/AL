namespace AL.Desktop;

/// <summary>The voice settings of a recording and the revision of the memory selection it starts in.</summary>
internal interface IVoiceSettings
{
    AssistantVoiceOptions Voice { get; }
    int Revision { get; }
}

/// <summary>Where a recording writes and shows itself.</summary>
internal interface IVoiceEditor
{
    bool Connected { get; }
    string Draft { get; }
    int MaxLength { get; }
    string DraftHint { get; }
    bool Focused { get; }
    /// <summary>The window is active and the panel is on screen.</summary>
    bool Attended { get; }
    /// <summary>The person looks at the editor, with no dialog above it.</summary>
    bool CanSend { get; }
    void Starting();
    void Listening(bool handsFree, string backend);
    void Level(int amplitude);
    void Type(string transcript);
    void Stopping(bool listening);
    void Decoding(bool send);
    /// <summary>The transcript that is on its way stays a draft.</summary>
    void KeepingDraft();
    void Show(string status);
    void Restore(string draft);
    void Ended();
}

/// <summary>One recording at a time: when it ends, what it wrote and whether the person wants it sent. It never sends
/// anything itself.</summary>
/// <param name="held">The shortcut that opened hands-free recording is still down.</param>
/// <param name="post">Runs an update of the recording on the UI thread.</param>
internal sealed class AskVoice(IVoiceSettings settings, IVoiceEditor editor, Func<IVoiceSource> microphone,
    Func<bool> held, Action<Action> post)
{
    private CancellationTokenSource? recording;
    private TaskCompletionSource? stop;
    private string beforeCapture = "";
    private bool submit, decoding, listening;

    internal Action<AssistantCue, int> PlayCue { get; set; } = AssistantVoiceCues.Play;
    internal bool Recording => recording is not null;
    internal AskSubmission Submission { get; private set; }

    internal void Cue(AssistantCue cue)
    {
        if (editor.Connected && settings.Voice is { Sounds: true, Volume: > 0 } options) PlayCue(cue, options.Volume);
    }

    /// <summary>The person looked away: the text stays a draft.</summary>
    internal void Disarm() => submit = false;

    internal void Cancel()
    {
        if (recording is not { } current) return;
        submit = false;
        if (listening) AssistantVoiceCues.Play(AssistantCue.Captured, 0);
        // Restore the original text synchronously. A worker can take longer to unwind
        // than a feature toggle or a switch to a different project.
        editor.Restore(beforeCapture);
        editor.Show("Recording cancelled.");
        End();
        current.Cancel();
    }

    internal void Finish(bool send, AskSubmission submission = AskSubmission.Default)
    {
        if (stop is not { Task.IsCompleted: false } open)
        {
            if (decoding && !submit) editor.KeepingDraft();
            return;
        }
        // Volume zero plays nothing and drops a ready cue that has not sounded yet.
        if (listening) AssistantVoiceCues.Play(AssistantCue.Captured, 0);
        submit = send;
        Submission = submission;
        editor.Stopping(listening);
        // Last, so that the end of the recording sees the wish to send.
        open.TrySetResult();
    }

    /// <returns>Whether the person wants the final text sent.</returns>
    internal async Task<bool> RecordAsync(bool handsFree)
    {
        if (Recording) return false;
        var options = settings.Voice;
        var original = beforeCapture = editor.Draft;
        var prefix = original.Trim();
        var revision = settings.Revision;
        var endpoint = handsFree && options.EndOnPause ? new AssistantEndpoint(options.PauseMs) : null;
        // Ignore the short ready cue and room echo for endpointing. Keep all microphone audio for STT.
        var ignore = options.Sounds && options.Volume > 0 ? 3 : 0;
        var heardPreview = false;
        var ready = false;
        using var cancel = new CancellationTokenSource();
        var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        (recording, stop, submit) = (cancel, finish, false);
        Submission = AskSubmission.Default;
        editor.Starting();

        string Combine(string transcript) => string.Join(" ", new[] { prefix, transcript.Trim() }
            .Where(s => s.Length > 0));
        void Incomplete(string reason)
        {
            if (recording != cancel || revision != settings.Revision || !editor.Connected) return;
            if (heardPreview)
                editor.Show("Only a live preview was recovered. Review the draft before sending.");
            else
            {
                editor.Restore(original);
                editor.Show(reason);
            }
        }

        void Post(Action update, bool afterStop = false) => post(() =>
        {
            if (editor.Connected && recording == cancel && (afterStop || !finish.Task.IsCompleted) &&
                !cancel.IsCancellationRequested) update();
        });

        try
        {
            using var source = microphone();
            var final = await source.RecordAsync(() => Post(() =>
            {
                if (ready) return;
                ready = listening = true;
                editor.Listening(handsFree, source.Backend);
                Cue(AssistantCue.Listening);
            }), amplitude => Post(() =>
            {
                if (!ready) return;
                editor.Level(amplitude);
                if (ignore > 0) { ignore--; return; }
                if (endpoint?.Push(amplitude) == true)
                    Finish(options.AutoSubmit && !held() && heardPreview && prefix.Length == 0 && editor.Focused);
            }), preview => Post(() =>
            {
                if (!ready || string.IsNullOrWhiteSpace(preview.Text)) return;
                heardPreview = true;
                endpoint?.ObserveTranscript();
                var live = Combine(preview.Text);
                editor.Type(live[..Math.Min(editor.MaxLength, live.Length)]);
            }), () => Post(Captured, afterStop: true), finish.Task, cancel.Token);
            cancel.Token.ThrowIfCancellationRequested();
            if (!editor.Connected || revision != settings.Revision) return false;
            if (!ready || string.IsNullOrWhiteSpace(final))
            {
                Incomplete(source.Notice ??
                    (ready ? "No speech recognized. Press STT to retry or type your question." : "STT stopped before recording."));
                if (ready) Cue(AssistantCue.Error);
                return false;
            }
            var line = Combine(final);
            editor.Type(line[..Math.Min(editor.MaxLength, line.Length)]);
            // A text that may lack its end is never sent on its own.
            var send = submit && source.Notice is null && editor.CanSend && line.Length <= editor.MaxLength;
            editor.Show(line.Length > editor.MaxLength
                ? "Question shortened. Review before sending." : source.Notice ?? editor.DraftHint);
            if (editor.Attended) Cue(AssistantCue.Captured);
            return send;
        }
        catch (OperationCanceledException)
        {
            if (recording == cancel && listening) AssistantVoiceCues.Play(AssistantCue.Captured, 0);
            Incomplete("STT timed out. Press STT to retry or type your question.");
        }
        catch (VoiceLoadingException e)
        {
            Incomplete(e.Message);
        }
        catch (Exception e) when (AssistantOptions.Expected(e))
        {
            Incomplete(e is IOException && options.Device == VoiceDevice.GPU && !options.Fallback
                ? "Check CUDA and microphone access, or enable CPU fallback in Settings."
                : "STT unavailable. Check your microphone or type instead.");
            if (!cancel.IsCancellationRequested) Cue(AssistantCue.Error);
        }
        finally
        {
            if (recording == cancel) End();
        }
        return false;
    }

    private void End()
    {
        (recording, stop, decoding, listening) = (null, null, false, false);
        beforeCapture = "";
        editor.Ended();
    }

    // Also runs when the worker reached its sample cap without a Stop.
    private void Captured()
    {
        stop?.TrySetResult();
        (decoding, listening) = (true, false);
        editor.Decoding(submit);
    }
}
