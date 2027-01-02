using AL.Desktop;
using static AskMemory;

/// <summary>Recording and gestures with a substitute microphone and editor. A recording only ends with the wish to
/// send, it never sends.</summary>
internal static class AskVoiceChecks
{
    internal static async Task RunAsync()
    {
        await CheckManualAsync();
        await CheckAutomaticAsync();
        await CheckMissingResultAsync();
        await CheckKeptDraftAsync();
        CheckGestures();
        Console.WriteLine("PASS Ask AL voice: manual and automatic sending, drafts that stay, cancel, " +
            "cues and gestures");
    }

    private static async Task CheckManualAsync()
    {
        var test = new Harness();
        var pending = test.Voice.RecordAsync(handsFree: false);
        Check(test.Voice.Recording && test.Editor.Listens, "recording");
        test.Microphone.Level(30);
        test.Voice.Finish(send: false);
        Check(!await pending && test.Editor.Draft == "final words" && !test.Voice.Recording, "Stop leaves a draft");
        test.Editor.Draft = "typed";
        pending = test.Voice.RecordAsync(handsFree: true);
        test.Voice.Finish(send: true);
        Check(await pending && test.Editor.Draft == "typed final words", "Enter during a recording sends");
        test.Editor.CanSend = false;
        test.Editor.Draft = "";
        pending = test.Voice.RecordAsync(handsFree: true);
        test.Voice.Finish(send: true);
        Check(!await pending && test.Editor.Draft == "final words", "a covered or hidden editor keeps a draft");
        test.Editor.CanSend = true;
        test.Editor.Draft = "";
        pending = test.Voice.RecordAsync(handsFree: true);
        test.Voice.Cancel();
        Check(!await pending && test.Editor.Draft == "" && test.Editor.Status == "Recording cancelled.", "cancel");

        test.Editor.Draft = "typed";
        test.Microphone.IgnoreCancellation = true;
        pending = test.Voice.RecordAsync(handsFree: true);
        test.Microphone.Preview("discard me");
        test.Voice.Cancel();
        Check(!test.Voice.Recording && !test.Editor.Listens && test.Editor.Draft == "typed",
            "opting out releases the editor before the worker returns");
        test.Editor.Draft = "new words";
        test.Microphone.Preview("stale");
        test.Microphone.ReturnLate.SetResult();
        Check(!await pending && test.Editor.Draft == "new words", "a late final cannot replace a typed draft");
    }

    private static async Task CheckAutomaticAsync()
    {
        Check(await PauseAsync(autoSubmit: true), "automatic sending after a pause");
        Check(!await PauseAsync(autoSubmit: false), "automatic sending off");
        Check(!await PauseAsync(autoSubmit: true, preview: false), "no recognized preview");
        Check(!await PauseAsync(autoSubmit: true, draft: "typed"), "a typed draft is not sent by a pause");
        Check(!await PauseAsync(autoSubmit: true, focused: false), "the person left the editor");
        Check(!await PauseAsync(autoSubmit: true, held: true), "the shortcut is still held");
    }

    private static async Task CheckMissingResultAsync()
    {
        var test = new Harness();
        test.Editor.Draft = "Existing";
        test.Microphone.Final = " ";
        var pending = test.Voice.RecordAsync(handsFree: true);
        test.Microphone.Preview("Polski tekst");
        test.Voice.Finish(send: true);
        Check(!await pending && test.Editor.Draft == "Existing Polski tekst" &&
            test.Editor.Status.Contains("preview"), "keep the preview locally if final text is blank");

        pending = test.Voice.RecordAsync(handsFree: true);
        test.Voice.Finish(send: true);
        Check(!await pending && test.Editor.Draft == "Existing Polski tekst" &&
            test.Editor.Status.Contains("No speech"), "silence keeps the existing draft and offers a retry");

        test.Microphone.Failure = new IOException();
        pending = test.Voice.RecordAsync(handsFree: true);
        test.Microphone.Preview("recovered");
        test.Voice.Finish(send: true);
        Check(!await pending && test.Editor.Draft == "Existing Polski tekst recovered" &&
            test.Editor.Status.Contains("preview"), "a decoder failure cannot send a preview");

        test.Microphone.Failure = null;
        pending = test.Voice.RecordAsync(handsFree: true);
        test.Microphone.Preview("discard");
        test.Voice.Cancel();
        Check(!await pending && test.Editor.Draft == "Existing Polski tekst recovered", "Esc discards previews");
    }

    private static async Task CheckKeptDraftAsync()
    {
        var test = new Harness();
        test.Microphone.Decode = new();
        var pending = test.Voice.RecordAsync(handsFree: true);
        test.Voice.Finish(send: true);
        test.Microphone.Captured();
        test.Voice.Disarm();
        test.Voice.Finish(send: false);
        test.Microphone.Decode.SetResult();
        Check(!await pending && test.Editor.KeptDraft, "looking away keeps a transcript that is on its way");
        test = new Harness();
        test.Microphone.Decode = new();
        pending = test.Voice.RecordAsync(handsFree: true);
        test.Voice.Finish(send: true);
        test.Microphone.Captured();
        test.Settings.Revision++;
        test.Microphone.Decode.SetResult();
        Check(!await pending && test.Editor.Draft != "final words", "changed projects drop the transcript");
    }

    private static void CheckGestures()
    {
        var settings = new AskMemory { Voice = new() { Sounds = false, Warm = false } };
        Check(settings.Voice.ListenOnOpen && !settings.Voice.AutoSubmit, "new installations listen but do not send");
        var test = new Harness();
        var view = new Keys();
        var gestures = new AskVoiceGestures(view, test.Voice, settings, update => update());
        gestures.Activate(shortcut: false, opening: true);
        Check(view.Recordings is [true] && !gestures.Held, "listening on opening an empty popup");
        view.Draft = "draft";
        gestures.Activate(shortcut: false, opening: true);
        view.ShowingAnswer = true;
        view.Draft = "";
        gestures.Activate(shortcut: false, opening: true);
        Check(view.Recordings.Count == 1, "not over a draft or an answer");
        view.ShowingAnswer = false;
        gestures.Activate(shortcut: true, opening: true);
        Check(view.Recordings.Count == 2 && gestures.Held, "the opening shortcut is held, so a pause must not send");
        gestures.Release();
        Check(!gestures.Held, "released");
        settings.Voice = settings.Voice with { ListenOnOpen = false };
        gestures.Activate(shortcut: false, opening: true);
        Check(view.Recordings.Count == 2, "respect the opt-out on open");
        gestures.Activate(shortcut: true, opening: false);
        gestures.Release();
        gestures.Activate(shortcut: true, opening: false);
        Check(view.Recordings is [_, _, true], "a double tap opens hands-free recording");
        view.CanListen = false;
        gestures.Activate(shortcut: true, opening: false);
        view.Installed = false;
        view.CanListen = true;
        gestures.Activate(shortcut: true, opening: false);
        Check(view.Recordings.Count == 3 && view.Progress is null, "nothing without a voice package or a free panel");
    }

    private static async Task<bool> PauseAsync(bool autoSubmit, bool preview = true, string draft = "",
        bool focused = true, bool held = false)
    {
        var test = new Harness(held);
        test.Settings.Voice = new() { Sounds = false, AutoSubmit = autoSubmit, PauseMs = 800 };
        test.Editor.Draft = draft;
        test.Editor.Focused = focused;
        var pending = test.Voice.RecordAsync(handsFree: true);
        if (preview) test.Microphone.Preview("final");
        for (var i = 0; i < 20; i++) test.Microphone.Level(60);
        for (var i = 0; i < 20; i++) test.Microphone.Level(0);
        if (!pending.IsCompleted) test.Voice.Finish(send: false);
        return await pending;
    }

    private static void Check(bool success, string stage)
    {
        if (!success) throw new InvalidOperationException("Ask AL voice: " + stage);
    }

    private sealed class Harness
    {
        internal Harness(bool held = false) =>
            Voice = new(Settings, Editor, () => Microphone, () => held, update => update())
            {
                PlayCue = (_, _) => { }
            };

        internal AskMemory Settings { get; } = new() { Voice = new() { Sounds = false } };
        internal Box Editor { get; } = new();
        internal Speech Microphone { get; } = new();
        internal AskVoice Voice { get; }
    }

    /// <summary>A microphone that the check drives: its callbacks run on the calling thread.</summary>
    private sealed class Speech : IVoiceSource
    {
        private Action<int>? levels;
        private Action<VoicePreview>? previews;
        private Action? captured;

        internal TaskCompletionSource? Decode;
        internal string Final = "final words";
        internal Exception? Failure;
        internal bool IgnoreCancellation;
        internal TaskCompletionSource ReturnLate { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public string Backend => "CPU";
        internal void Level(int amplitude) => levels?.Invoke(amplitude);
        internal void Preview(string text) => previews?.Invoke(new(16000, text));
        internal void Captured() => captured?.Invoke();

        public async Task<string> RecordAsync(Action listening, Action<int> level, Action<VoicePreview> preview,
            Action capturing, Task stop, CancellationToken token)
        {
            (levels, previews, captured) = (level, preview, capturing);
            listening();
            if (IgnoreCancellation) await ReturnLate.Task;
            else await stop.WaitAsync(token);
            if (Decode is { } decode) await decode.Task.WaitAsync(token);
            else capturing();
            if (Failure is not null) throw Failure;
            return Final;
        }

        public void Dispose() { }
    }

    internal sealed class Box : IVoiceEditor
    {
        internal string Status = "";
        internal bool Listens, KeptDraft;

        public bool Connected => true;
        public string Draft { get; set; } = "";
        public string DraftHint => "Draft ready";
        public int MaxLength => 2000;
        public bool Focused { get; set; } = true;
        public bool Attended => true;
        public bool CanSend { get => canSend && Focused; set => canSend = value; }
        private bool canSend = true;
        public void Starting() => KeptDraft = false;
        public void Listening(bool handsFree, string backend) => Listens = true;
        public void Level(int amplitude) { }
        public void Type(string transcript) => Draft = transcript;
        public void Stopping(bool listening) { }
        public void Decoding(bool send) { }
        public void KeepingDraft() => KeptDraft = true;
        public void Show(string status) => Status = status;
        public void Restore(string draft) => Draft = draft;
        public void Ended() => Listens = false;
    }

    private sealed class Keys : IVoiceGestureView
    {
        internal List<bool> Recordings { get; } = [];
        internal double? Progress;

        public bool Installed { get; set; } = true;
        public bool CanListen { get; set; } = true;
        public bool ShowingAnswer { get; set; }
        public bool Focused => true;
        public string Draft { get; set; } = "";
        public bool ButtonHeld => false;
        public void Warm() { }
        public void Holding(double? progress) => Progress = progress;

        public Task RecordAsync(bool handsFree)
        {
            Recordings.Add(handsFree);
            return Task.CompletedTask;
        }
    }
}
