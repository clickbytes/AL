using AL.Desktop;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using static AssistantInteraction;
using static SubstituteSessionHost;

internal static class AssistantVoiceViewChecks
{
    internal static void Run(TerminalWindow window, AssistantService service, VoiceChecks.Speech source,
        List<AssistantCue> cues, TextBox question, AssistantPanel panel, QuickAskSurface quick, Func<int> calls)
    {
        T Find<T>(string name) where T : Control => window.GetVisualDescendants().OfType<T>().Single(x => x.Name == name);
        void Click(string name)
        {
            var button = Find<Button>(name);
            Check(button.IsEffectivelyVisible && button.IsEnabled, "voice control " + name);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            VisualConsistencyChecks.Flush(window);
        }
        void Tap()
        {
            const RawInputModifiers chord = RawInputModifiers.Control | RawInputModifiers.Meta;
            window.KeyPress(Key.R, chord, PhysicalKey.R, "");
            window.KeyRelease(Key.R, chord, PhysicalKey.R, "");
            VisualConsistencyChecks.Flush(window);
        }
        void Pause(int count)
        {
            for (int i = 0; i < count; i++) source.Level!(0);
            VisualConsistencyChecks.Flush(window);
        }

        question.Text = "";
        Click("QuickAskClose");
        var starts = source.Starts;
        var baseline = calls();
        source.Ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        cues.Clear();
        Tap();
        Check(quick.IsVisible && question.IsFocused && source.Starts == starts, "tap only focuses");
        Tap();
        WaitUntil(() => source.Starts == starts + 1, "double tap starts hands-free");
        var pulse = Find<Border>("AskVoicePulse");
        var microphone = Find<Button>("AssistantVoice");
        var phase = Find<TextBlock>("AskVoiceState");
        Check(question.IsReadOnly && cues.Count == 0 && !Find<VoiceMeter>("QuickAskMeter").IsEffectivelyVisible &&
            !pulse.IsEffectivelyVisible && microphone.Content as string == "Cancel" &&
            !phase.Text!.Contains("REC") && quick.BorderThickness.Left == 1,
            "no ready cue until LISTENING");
        source.Ready.SetResult();
        source.Ready = null;
        WaitUntil(() => question.Text == "Sprawdź błędy", "hands-free preview");
        Check(cues is [AssistantCue.Listening] && phase.Text!.Contains("REC") &&
            quick.BorderThickness.Left == 2 && pulse.IsEffectivelyVisible && microphone.Content as string == "■ Stop",
            "one ready cue, local Stop pulse and red outline");
        VisualConsistencyChecks.Flush(window);
        WaitForPopup(window, quick);
        var recording = quick.Bounds;
        Check(Math.Abs(recording.Width - window.ClientSize.Width * .8) < 12 &&
            Math.Abs(recording.Height - window.ClientSize.Height * .2) < 36 &&
            Find<TextBlock>("AskRecordingHelp").IsEffectivelyVisible &&
            !Find<Button>("QuickAskSettings").IsEffectivelyVisible && question.IsFocused,
            $"wide capture shows the transcript and its controls ({recording} over {window.ClientSize})");
        VisualConsistencyChecks.Capture(window, TerminalTheme.Carbon, 1, "ask-listening");
        var previousHeight = window.Height;
        window.Height = 2160;
        VisualConsistencyChecks.Flush(window);
        var tallCapture = quick.Bounds;
        Check(Math.Abs(tallCapture.Height - window.ClientSize.Height * .2) < 3 &&
            question.IsFocused && question.Text == "Sprawdź błędy", "resize keeps the live transcript in focus");
        Pause(18);
        Check(question.IsReadOnly && calls() == baseline, "short pause keeps listening");
        source.Delay = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Pause(1);
        WaitUntil(() => phase.Text == "Transcribing · draft", "worker closed the microphone before FINAL");
        Check(!pulse.IsEffectivelyVisible && quick.BorderThickness.Left == 1 && question.IsReadOnly,
            "no microphone indicators while decoding");
        VisualConsistencyChecks.Flush(window);
        Check(quick.Bounds.Height > tallCapture.Height + 70 && Math.Abs(quick.Bounds.Bottom - tallCapture.Bottom) <= 1,
            "review grows upwards even on a tall screen");
        window.Height = previousHeight;
        VisualConsistencyChecks.Flush(window);
        Check(quick.Bounds.Height > recording.Height + 70 && Math.Abs(quick.Bounds.Bottom - recording.Bottom) <= 1 &&
            Find<Button>("QuickAskSettings").IsEffectivelyVisible &&
            Find<TextBox>("AssistantQuestion") == question && question.IsFocused,
            "closing the microphone expands the same bottom-aligned editor while decoding");
        source.Delay.SetResult();
        source.Delay = null;
        WaitUntil(() => !question.IsReadOnly, "finish after silence");
        VisualConsistencyChecks.Flush(window);
        var outcome = Find<TextBlock>("AskInputHint");
        Check(outcome.IsEffectivelyVisible && outcome.Text!.Contains("Enter to review"),
            "finishing shows how to ask without sending");
        VisualConsistencyChecks.Capture(window, TerminalTheme.Carbon, 1, "ask-draft");
        Check(cues is [AssistantCue.Listening, AssistantCue.Captured] && calls() == baseline &&
            question.Text == source.Final && quick.BorderThickness.Left == 1, "default hands-free leaves draft");
        source.Preview!(new(32000, "stale"));
        Check(question.Text == source.Final, "ignore late preview");
        source.Refuse = true;
        Click("AssistantVoice");
        Check(cues[^1] == AssistantCue.Error && !question.IsReadOnly && question.Text == source.Final, "denied microphone keeps draft");
        Check(outcome.IsEffectivelyVisible && outcome.Text!.Contains("microphone"),
            "unavailable microphone feedback survives leaving recording mode");
        source.Refuse = false;
        source.TimeLimit = true;
        source.Delay = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Click("AssistantVoice");
        WaitUntil(() => phase.Text == "Transcribing · draft", "natural cap before delayed FINAL");
        Check(!pulse.IsEffectivelyVisible && !Find<VoiceMeter>("QuickAskMeter").IsEffectivelyVisible,
            "natural cap ended the microphone without waiting for the text");
        source.Delay.SetResult();
        source.Delay = null;
        source.TimeLimit = false;
        WaitUntil(() => !question.IsReadOnly, "time limit retains a draft");
        Check(calls() == baseline, "time limit does not submit");
        // Listening on opening needs an empty draft and no answer on screen.
        Click("QuickAskNew");
        question.Text = "";
        Click("QuickAskClose");

        var voice = service.Voice with { ListenOnOpen = true, AutoSubmit = true, Sounds = false };
        var (revision, scope) = (service.Revision, service.Options);
        Wait(service.SaveVoiceAsync(voice, service.Voice));
        Check(service.Voice == voice && service.Revision == revision && service.Options == scope,
            "voice settings leave project memory, approvals and drafts alone");
        cues.Clear();
        Click("QuickAskLauncher");
        WaitUntil(() => question.Text == "Sprawdź błędy", "listen on opening an empty popup");
        Pause(19);
        WaitUntil(() => AlDialogHost.For(window).IsOpen, "automatic ask must review sources");
        Check(calls() == baseline && cues.Count == 0, "no provider before approval and no muted cue");
        Click("AssistantReviewAccept");
        WaitUntil(() => calls() == baseline + 1 && string.IsNullOrEmpty(question.Text), "one approved automatic question");

        Click("QuickAskDock");
        source.Delay = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Click("AssistantVoice");
        WaitUntil(() => question.Text == "Sprawdź błędy", "docked microphone");
        Pause(19);
        window.Terminal.Focus();
        VisualConsistencyChecks.Flush(window);
        source.Delay.SetResult();
        source.Delay = null;
        WaitUntil(() => !question.IsReadOnly, "docked final transcript");
        Check(calls() == baseline + 1 && question.Text == source.Final, "losing focus before final disarms auto-submit");

        Click("AssistantFloat");
        WaitUntil(() => quick.IsVisible && question.IsFocused, "float voice draft");
        question.Text = "Keep this";
        Click("AssistantVoice");
        WaitUntil(() => question.Text!.StartsWith("Keep this Sprawdź"), "prefix preview");
        Pause(19);
        WaitUntil(() => !question.IsReadOnly, "finish prefixed recording");
        Check(calls() == baseline + 1 && question.Text == "Keep this " + source.Final, "never auto-submit an existing draft");
        Console.WriteLine("PASS Ask AL readiness, double tap, pause, draft, approval, mute, focus, late preview and permission failure");
    }
}
