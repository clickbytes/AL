using AL.Desktop;
using AL.Session.Contracts;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

internal static class VoiceChecks
{
    internal sealed class Speech : IVoiceSource
    {
        internal bool Started, Cancelled;
        internal Action<VoicePreview>? Preview;
        internal Action<int>? Level;
        internal string Final = "Sprawdź błędy w projekcie";
        internal bool TimeLimit;
        internal TaskCompletionSource? Delay;
        internal TaskCompletionSource? Release;
        internal Task? StopRequest;
        internal TaskCompletionSource? Ready;
        internal int Starts;
        internal bool Refuse;
        internal Action? BeforeFinal;
        public void Dispose() { }
        public async Task<string> RecordAsync(Action listening, Action<int> level, Action<VoicePreview> preview, Action captured, Task stop,
            CancellationToken cancellation)
        {
            Started = true;
            StopRequest = stop;
            Starts++;
            if (Refuse) throw new IOException("Fixture has no microphone.");
            if (Ready is not null && await Task.WhenAny(Ready.Task, stop).WaitAsync(cancellation) == stop) return "";
            cancellation.ThrowIfCancellationRequested();
            listening();
            Level = level;
            foreach (var value in new[] { 5, 23, 41, 58, 75, 43, 25, 16, 20, 33, 54 }) level(value);
            Preview = preview;
            preview(new(24000, "Sprawdź błędy"));
            try
            {
                if (!TimeLimit) await stop.WaitAsync(cancellation);
                if (Release is not null) await Release.Task.WaitAsync(cancellation);
                captured();
                if (Delay is not null) await Delay.Task.WaitAsync(cancellation);
            }
            finally { Cancelled = cancellation.IsCancellationRequested; }
            BeforeFinal?.Invoke();
            return Final;
        }
    }

    internal static void Run()
    {
        var source = new Speech();
        var window = new TerminalWindow(true) { Width = 970, Height = 580, CreateVoiceSource = () => source };
        try
        {
            window.Show();
            window.Activate();
            Flush();
            SubstituteSessionHost.WaitUntil(() => !window.BlocksTerminalInput, "initial host check");
            var first = new SessionInfo(Guid.NewGuid(), "pwsh", 12000, 1, 1, true, false);
            var second = first with { Id = Guid.NewGuid(), ProcessId = 12001 };
            var frame = new TerminalFrame(1, 50, 20, 11, 5, true, false, false,
                [new TerminalRun(5, 0, "PS E:\\AL > ", 0xDDEEFF, 0x15191F)], []);
            var shown = ConnectedFixture.ShowScreen(window, first);
            shown.Terminal.Show(frame);
            shown.Terminal.CanWrite = true;
            shown.Terminal.Focus();
            Flush();
            Border primary = shown;
            var originalStroke = primary.BorderBrush;
            var single = window.TranscribeAsync(true);
            Flush();
            CheckFrame(primary);
            Press(Key.Escape, PhysicalKey.Escape);
            Wait(single);
            Check(source.Cancelled && primary.BorderBrush == originalStroke, "cancel restores the primary focus border");

            source = new Speech();
            var split = ConnectedFixture.ShowSplit(window, first, second, frame);
            Flush();
            split.Terminal.Focus();
            Flush();
            var writes = new List<(Guid, string)>();
            split.Terminal.PasteWrite = shown.Terminal.PasteWrite = (_, session, part) =>
            {
                writes.Add((session.Id, part));
                return Task.FromResult(true);
            };

            if (VoiceProcess.Installed)
            {
                Check(FindButton("VoicePrompt").GetVisualDescendants().OfType<TextBlock>().Any(label => label.Text == "STT"),
                    "STT button label");
                Check(ShortcutCatalog.Find(WorkspaceActionIds.SpeechToText, null)?.Title == "Start STT",
                    "STT shortcut label");
                VisualConsistencyChecks.Capture(window, TerminalTheme.Carbon, 1, "voice-start");
                Click("VoicePrompt");
                Check(source.Started && Ghost().Text == "Sprawdź błędy", "one click records immediately");
                Check(window.GetVisualDescendants().OfType<VoiceMeter>().Single().Level == 54, "actual signal level");
                CheckLayout(split.Terminal);
                Press(Key.R, PhysicalKey.R, RawInputModifiers.Control | RawInputModifiers.Shift);
                CheckInsert("second shortcut");
                source = new Speech();
                const RawInputModifiers chord = RawInputModifiers.Control | RawInputModifiers.Shift;
                window.KeyPress(Key.R, chord, PhysicalKey.R, "");
                Flush();
                window.KeyPress(Key.R, chord, PhysicalKey.R, "");
                Flush();
                Check(source.Started && Editor().IsReadOnly, "auto-repeat does not stop capture");
                Pump(460);
                window.KeyRelease(Key.R, RawInputModifiers.None, PhysicalKey.R, "");
                CheckInsert("push to talk released");
                source = new Speech();
                Press(Key.R, PhysicalKey.R, RawInputModifiers.Control | RawInputModifiers.Shift);
                Check(source.Started && Editor().IsReadOnly, "direct STT shortcut");
                Press(Key.Enter, PhysicalKey.Enter);
                CheckInsert("Enter");
                source = new Speech();
            }
            var cancelled = window.TranscribeAsync(startImmediately: false);
            Flush();
            if (cancelled.IsCompleted) cancelled.GetAwaiter().GetResult();
            Check(AlDialogHost.For(window).IsOpen, "palette opens on the writer");
            Check(AlDialogHost.For(window).Title?.StartsWith("STT · ", StringComparison.Ordinal) == true,
                "STT dialog title");
            Check(AutomationProperties.GetName(Editor()) == "STT transcript", "accessible STT editor name");
            Check(!source.Started, "a dialog by itself must not start recording");
            Click("VoiceRecord");
            Check(source.Started && !Editor().IsEffectivelyVisible && Ghost().Text == "Sprawdź błędy" && writes.Count == 0,
                "read-only preview");
            VisualConsistencyChecks.Capture(window, TerminalTheme.Carbon, 1, "voice-live");
            CheckLayout(split.Terminal);
            var border = RecordingBorder();
            CheckFrame(split);
            var viewport = split.Terminal.Bounds;
            for (var i = 0; i < 24; i++) source.Level!(0);
            var quiet = ColorOf(border);
            VisualConsistencyChecks.Capture(window, TerminalTheme.Carbon, 1, "voice-quiet");
            for (var i = 0; i < 5; i++) source.Level!(50);
            var speaking = ColorOf(border);
            for (var i = 0; i < 5; i++) source.Level!(95);
            var loud = ColorOf(border);
            Check(quiet.R > quiet.G && speaking.R > quiet.R && loud.R > speaking.R,
                "pane border stays red at silence, brightens at -30 dBFS and again at -3 dBFS");
            source.Level!(0);
            Check(ColorOf(border).R < loud.R && ColorOf(border).R > speaking.R, "brief pauses fade gradually");
            Flush();
            Check(split.Terminal.Bounds == viewport, "speech level never resizes the terminal");
            VisualConsistencyChecks.Capture(window, TerminalTheme.Carbon, 1, "voice-loud");
            var reduced = new VoiceRecordingBorder(light: true, reduced: true);
            reduced.Begin();
            var still = ColorOf(reduced);
            reduced.ShowLevel(100);
            Check(still == ColorOf(reduced) && still.R > still.G, "reduced effects keep a solid red border");
            source.Preview!(new(32000, string.Concat(Enumerable.Repeat("Zobacz, co zmieniło się w tym projekcie. ", 12)) +
                "Sprawdź też ścieżkę źródłową."));
            window.Width = 740;
            Flush();
            var terminal = split.Terminal;
            var edge = frame with { CursorRow = 18, CursorColumn = 34, Runs = [] };
            terminal.Show(edge);
            Flush();
            CheckLayout(terminal);
            CheckFrame(split);
            Check(Ghost().Text!.EndsWith("źródłową.", StringComparison.Ordinal), "late revision replaces preview");
            VisualConsistencyChecks.Capture(window, TerminalTheme.Carbon, 1, "voice-edge");
            terminal.Show(edge with { CursorVisible = false });
            Flush();
            CheckLayout(terminal);
            VisualConsistencyChecks.Capture(window, TerminalTheme.Carbon, 1, "voice-hidden");
            window.Width = 970;
            terminal.Show(frame);
            Flush();
            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, "");
            window.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, "");
            Wait(cancelled);
            Check(source.Cancelled && split.Terminal.IsFocused && writes.Count == 0, "cancel stops the source");

            source = new Speech { Final = "A\r\nB\tC\u001bD" };
            var held = window.TranscribeAsync(true);
            Flush();
            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "");
            Flush();
            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "");
            Flush();
            Check(source.StopRequest!.IsCompleted && !held.IsCompleted && writes.Count == 0,
                "Enter requests stop immediately but repeat cannot reach the shell");
            SubstituteSessionHost.WaitUntil(() => !RecordingBorder().IsEffectivelyVisible, "release after Enter");
            window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "");
            Wait(held);
            CheckInsert("one clean line after Enter release", "A B C D");

            source = new Speech
            {
                Delay = new(TaskCreationOptions.RunContinuationsAsynchronously),
                Release = new(TaskCreationOptions.RunContinuationsAsynchronously)
            };
            var late = window.TranscribeAsync(true);
            Flush();
            Click("VoiceStop");
            Check(RecordingBorder().IsEffectivelyVisible, "recording remains visible until device release");
            source.Release.SetResult();
            SubstituteSessionHost.WaitUntil(() => !RecordingBorder().IsEffectivelyVisible, "capture ended before final recognition");
            Check(!RecordingBorder().IsEffectivelyVisible && !Editor().IsEffectivelyVisible, "finishing without a border or popup");
            Press(Key.Escape, PhysicalKey.Escape);
            Wait(late);
            Check(source.Cancelled && writes.Count == 0, "Esc cancels late recognition");

            source = new Speech();
            var clicked = window.TranscribeAsync(true);
            Flush();
            Click("VoiceStop");
            Wait(clicked);
            CheckInsert("stop button");
            source = new Speech { Final = "" };
            var silence = window.TranscribeAsync(true);
            Flush();
            Press(Key.Enter, PhysicalKey.Enter);
            Wait(silence);
            Check(writes.Count == 0 && !AlDialogHost.For(window).IsOpen, "silence leaves no dialog or input");

            source = new Speech { TimeLimit = true };
            var timed = window.TranscribeAsync(true);
            Flush();
            CheckDraft();
            Check(writes.Count == 0, "no implicit insertion at the time limit");
            VisualConsistencyChecks.Capture(window, TerminalTheme.Carbon, 1, "voice-draft");
            Press(Key.Enter, PhysicalKey.Enter);
            Wait(timed);
            CheckInsert("explicit insertion after time limit");

            var accepted = Review();
            Editor().Text = "Sprawdź błędy\nw AL";
            Click("VoiceMore");
            Check(Editor().Text == "Sprawdź błędy\nw AL" && Ghost().Text == "Sprawdź błędy" && Editor().IsReadOnly,
                "revisable preview is separate from corrected draft");
            Press(Key.Enter, PhysicalKey.Enter, RawInputModifiers.Control);
            Check(writes.Count == 0 && Editor().IsReadOnly, "no insertion while recording");
            Click("VoiceStop");
            SubstituteSessionHost.WaitUntil(() => !Editor().IsReadOnly, "append review");
            Check(Editor().Text == "Sprawdź błędy\nw AL Sprawdź błędy w projekcie", "append to corrected draft");
            VisualConsistencyChecks.Capture(window, TerminalTheme.Carbon, 1, "voice-review");
            Press(Key.Enter, PhysicalKey.Enter, RawInputModifiers.Control);
            Wait(accepted);
            Check(writes.SequenceEqual([(second.Id, "Sprawdź błędy w AL Sprawdź błędy w projekcie")]) && split.Terminal.IsFocused,
                "one line without Enter to the original pane");
            var original = window.settings.Current;
            void ToggleSpeech(bool enabled)
            {
                var state = original.Features.With(DesktopFeature.Stt, enabled);
                window.Services.Preferences.Publish(original with { Features = state });
                Flush();
                Check(window.settings.Current.Features == state, "apply STT opt-out");
            }

            // Disable and re-enable faster than the target polling timer.
            source = new Speech { Delay = new(TaskCreationOptions.RunContinuationsAsynchronously) };
            var revoked = window.TranscribeAsync(true);
            Flush();
            Click("VoiceStop");
            SubstituteSessionHost.WaitUntil(() => !RecordingBorder().IsEffectivelyVisible, "final decode before opt-out");
            ToggleSpeech(false);
            ToggleSpeech(true);
            source.Delay.SetResult();
            Wait(revoked);
            Check(source.Cancelled && writes.Count == 1, "late transcription cannot paste after re-enabling STT");

            var preserved = Review();
            Editor().Text = "keep my edits";
            Click("VoiceMore");
            ToggleSpeech(false);
            Check(Editor().Text == "keep my edits" && Editor().IsReadOnly && Editor().IsEffectivelyVisible &&
                !FindButton("VoiceInsert").IsEffectivelyVisible, "opting out keeps only the edited draft available to copy");
            ToggleSpeech(true);
            Press(Key.Enter, PhysicalKey.Enter, RawInputModifiers.Control);
            Check(writes.Count == 1 && !preserved.IsCompleted, "re-enabling cannot authorize an old draft");
            Press(Key.Escape, PhysicalKey.Escape);
            Wait(preserved);

            var stale = Review(byButton: true);
            ConnectedFixture.SetCurrent(split.Controller, second with { Epoch = 2 });
            Click("VoiceInsert");
            Wait(stale);
            Check(writes.Count == 1, "new writer must not receive the draft");
            ConnectedFixture.SetCurrent(split.Controller, second, frame);
            source = new Speech { BeforeFinal = () => ConnectedFixture.SetCurrent(split.Controller, second with { Epoch = 3 }) };
            var changed = window.TranscribeAsync(true);
            Flush();
            Click("VoiceStop");
            Wait(changed);
            Check(!AlDialogHost.For(window).IsOpen && writes.Count == 1, "epoch change during final discards draft");
            ConnectedFixture.SetCurrent(split.Controller, second, frame);
            source = new Speech();
            // Headless windows do not send each other OS activation notifications.
            var platform = window.PlatformImpl!;
            void Signal(string name) => ((Action)platform.GetType().GetProperty(name)!.GetValue(platform)!)();
            var pending = window.TranscribeAsync(true);
            Signal("Deactivated");
            Wait(pending);
            Check(!source.Started, "deactivation before Loaded prevents capture");
            Signal("Activated");
            var active = window.TranscribeAsync(true);
            Flush();
            Signal("Deactivated");
            SubstituteSessionHost.WaitUntil(() => Ghost().Text == source.Final, "deactivation stops capture");
            Signal("Activated");
            CheckDraft();
            Press(Key.Escape, PhysicalKey.Escape);
            Wait(active);
            Check(writes.Count == 1, "losing focus stops without inserting");
            source = new Speech { Delay = new(TaskCreationOptions.RunContinuationsAsynchronously) };
            var interrupted = window.TranscribeAsync(true);
            Flush();
            Press(Key.Enter, PhysicalKey.Enter);
            Signal("Deactivated");
            Signal("Activated");
            source.Delay.SetResult();
            SubstituteSessionHost.WaitUntil(() => Ghost().Text == source.Final, "interrupted stop retains a draft");
            CheckDraft();
            Press(Key.Escape, PhysicalKey.Escape);
            Wait(interrupted);
            Check(writes.Count == 1, "returning to the window cannot reinstate a pending paste");
            source = new Speech();
            var detached = window.TranscribeAsync(true);
            Flush();
            ConnectedFixture.SetCurrent(split.Controller, null);
            DispatcherPump.Until(() => detached.IsCompleted, "losing the target did not end the capture");
            Wait(detached);
            Check(source.Cancelled && writes.Count == 1, "losing the target cancels capture");
            Console.WriteLine("PASS voice single-step insertion, Enter repeat, hold, toggle, primary and split pane dBFS borders, review, timeout, cancellation and writer safety");

            void CheckInsert(string stage, string text = "Sprawdź błędy w projekcie")
            {
                SubstituteSessionHost.WaitUntil(() => writes.Count > 0 && split.Terminal.IsFocused, stage);
                Check(writes.SequenceEqual([(second.Id, text)]) && !AlDialogHost.For(window).IsOpen, stage);
                writes.Clear();
            }

            Task Review(bool byButton = false)
            {
                source = new Speech();
                var job = window.TranscribeAsync(startImmediately: false);
                Flush();
                Click("VoiceRecord");
                if (byButton) Click("VoiceEdit");
                else Press(Key.Enter, PhysicalKey.Enter, RawInputModifiers.Shift);
                SubstituteSessionHost.WaitUntil(() => !Editor().IsReadOnly, "Voice review was not enabled.");
                Check(Editor().Text == "Sprawdź błędy w projekcie", "preview replaced by final text");
                return job;
            }
        }
        finally { window.Close(); }

        void Flush() => VisualConsistencyChecks.Flush(window);
        static void Pump(int milliseconds)
        {
            using var timeout = new CancellationTokenSource(milliseconds);
            Dispatcher.UIThread.MainLoop(timeout.Token);
        }
        void Press(Key key, PhysicalKey physical, RawInputModifiers mods = RawInputModifiers.None)
        {
            window.KeyPress(key, mods, physical, "");
            window.KeyRelease(key, mods, physical, "");
            Flush();
        }
        void Wait(Task task)
        {
            SubstituteSessionHost.WaitUntil(() => task.IsCompleted, "Voice dialog did not close.");
            task.GetAwaiter().GetResult();
            Flush();
        }
        TextBox Editor() => window.GetVisualDescendants().OfType<TextBox>().Single(b => b.Name == "VoiceText");
        VoiceRecordingBorder RecordingBorder() => window.GetVisualDescendants().OfType<VoiceRecordingBorder>().Single();
        void CheckFrame(Border target)
        {
            var border = RecordingBorder();
            var origin = border.TranslatePoint(default, target);
            Check(border.IsEffectivelyVisible && !border.IsHitTestVisible && origin == default(Point) &&
                border.Bounds.Size == target.Bounds.Size && border.Bounds.Height < window.ClientSize.Height,
                $"recording outline at {origin}, {border.Bounds.Size} must fit {target.Bounds.Size}");
        }
        static Color ColorOf(VoiceRecordingBorder border) => ((ISolidColorBrush)border.BorderBrush!).Color;
        void CheckDraft() => Check(!RecordingBorder().IsEffectivelyVisible && !Editor().IsEffectivelyVisible &&
            Ghost().Text == source.Final, "final draft remains inline");
        TextBlock Ghost() => window.GetVisualDescendants().OfType<TextBlock>().Single(b => b.Name == "VoiceGhost" && b.IsEffectivelyVisible);
        void CheckLayout(TerminalView terminal)
        {
            var viewport = new Rect(terminal.Bounds.Size).Inflate(1);
            foreach (var name in new[] { "VoiceMic", "VoiceStop", "VoiceCancel", "VoiceStatus", "VoiceDot" })
            {
                var part = window.GetVisualDescendants().OfType<Control>().Single(c => c.Name == name);
                var bounds = new Rect(part.TranslatePoint(default, terminal)!.Value, part.Bounds.Size);
                Check(part.IsEffectivelyVisible && bounds.Width > 0 && viewport.Contains(bounds), $"{name} inside target {bounds} in {viewport}");
                if (name == "VoiceMic" && terminal.CursorCell is { } cell)
                    Check(Math.Abs(cell.X - bounds.X) <= 1 && Math.Abs(cell.Y - bounds.Y) <= 1, $"mic {bounds} follows cursor {cell}");
            }
        }
        Button FindButton(string name) => window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == name);
        void Click(string name)
        {
            var button = FindButton(name);
            Check(button.IsEffectivelyEnabled && button.IsEffectivelyVisible, name);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Flush();
        }
    }

    private static void Check(bool success, string stage)
    {
        if (!success) throw new InvalidOperationException("Voice check failed at " + stage);
    }
}
