using AL.Desktop;
using AL.Session.Contracts;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

/// <summary>A model that is still loading, a recording that ended early and a failed GPU, as the overlay, the dialog
/// and the page for devices show them. The source is a substitute, no microphone opens.</summary>
internal static class VoiceNoticeChecks
{
    private const string Loading = "The speech model is still loading. Hold the key again in a moment.";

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
            return "half a sentence";
        }

        public void Dispose() { }
    }

    internal static void Run()
    {
        var source = new Source(loading: true);
        var window = new TerminalWindow(true) { Width = 970, Height = 580, CreateVoiceSource = () => source };
        try
        {
            window.Show();
            window.Activate();
            ConnectedFixture.StopResizing(window);
            Flush();
            SubstituteSessionHost.WaitUntil(() => !window.BlocksTerminalInput, "initial host check");
            var session = new SessionInfo(Guid.NewGuid(), "pwsh", 12000, 1, 1, true, false);
            ConnectedFixture.SetCurrent(window.Controller, session);
            window.RefreshInventory([session], session, connected: true);
            window.Terminal.Show(new TerminalFrame(1, 50, 20, 11, 5, true, false, false,
                [new TerminalRun(5, 0, "PS E:\\AL > ", 0xDDEEFF, 0x15191F)], []));
            window.Terminal.CanWrite = true;
            window.Terminal.Focus();
            var writes = new List<string>();
            window.Terminal.PasteWrite = (_, _, part) =>
            {
                writes.Add(part);
                return Task.FromResult(true);
            };
            Flush();

            var held = window.TranscribeAsync(true);
            Flush();
            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "");
            SubstituteSessionHost.WaitUntil(() => Shows(Loading), "the overlay says that the model is loading");
            window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "");
            Wait(held);
            Check(!AlDialogHost.For(window).IsOpen && window.Terminal.Feedback.Text == Loading && writes.Count == 0,
                "the pane keeps the message of a cold model");

            var opened = window.TranscribeAsync(startImmediately: false);
            Flush();
            Click("VoiceRecord");
            Press(Key.Enter, PhysicalKey.Enter);
            SubstituteSessionHost.WaitUntil(() => Shows(Loading), "the dialog says that the model is loading");
            Check(AlDialogHost.For(window).IsOpen && !opened.IsCompleted, "the dialog stays open");
            Press(Key.Escape, PhysicalKey.Escape);
            Wait(opened);

            source = new Source(loading: false);
            var early = window.TranscribeAsync(true);
            Flush();
            Press(Key.Enter, PhysicalKey.Enter);
            SubstituteSessionHost.WaitUntil(() => Shows("Draft · ended early"), "an early end keeps a draft");
            Check(Shows("half a sentence") && writes.Count == 0 &&
                window.Terminal.Feedback.Text == VoiceProcess.EndedEarly, "nothing is inserted on its own");
            Press(Key.Enter, PhysicalKey.Enter);
            Wait(early);
            Check(writes is ["half a sentence"], "the person inserts the draft");

            VoiceRuntime.Desktop.FailedRecording();
            Check(DeviceNote(), "the page for devices says why Auto uses the CPU");
            VoiceRuntime.Desktop.AllowGpu();
            Check(!DeviceNote(), "and no longer after a measurement");
            Console.WriteLine("PASS STT notices: cold model in overlay and dialog, early end as a draft, GPU failure");
        }
        finally { window.Close(); }

        static bool DeviceNote() => new VoiceDeviceSettings(new()).Children.OfType<TextBlock>()
            .Single(block => block.Name == "VoiceGpuFailed").IsVisible;
        void Flush() => VisualConsistencyChecks.Flush(window);
        bool Shows(string text) => window.GetVisualDescendants().OfType<TextBlock>()
            .Any(block => block.Text == text && block.IsEffectivelyVisible);
        void Press(Key key, PhysicalKey physical)
        {
            window.KeyPress(key, RawInputModifiers.None, physical, "");
            window.KeyRelease(key, RawInputModifiers.None, physical, "");
            Flush();
        }
        void Click(string name)
        {
            var button = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == name);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Flush();
        }
        void Wait(Task task)
        {
            SubstituteSessionHost.WaitUntil(() => task.IsCompleted, "Voice dialog did not close.");
            task.GetAwaiter().GetResult();
            Flush();
        }
    }

    private static void Check(bool success, string stage)
    {
        if (!success) throw new InvalidOperationException("Voice notice check failed at " + stage);
    }
}
