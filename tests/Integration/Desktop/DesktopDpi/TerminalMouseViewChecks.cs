using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>The mouse of a program, links and large pastes, with pointer events of the headless window.</summary>
internal static class TerminalMouseViewChecks
{
    private const RawInputModifiers Shift = RawInputModifiers.Shift;
    private const RawInputModifiers Control = RawInputModifiers.Control;

    internal static void Run()
    {
        CheckProgramMouse();
        CheckWheel();
        CheckLinks();
        CheckSlowProgram();
        CheckPaste();
        Console.WriteLine("PASS program mouse, Shift override, wheel, links, mouse write order and large paste");
    }

    internal sealed class Fixture : IDisposable
    {
        private readonly AttachmentState state;
        private readonly SessionController controller = new();
        private SessionInfo session = new(Guid.NewGuid(), "pwsh", 1, 1, 1, true, false);
        private long offset;
        internal List<string> Sent { get; } = [];
        internal List<string> Opened { get; } = [];
        internal TerminalView View { get; } = new() { CanWrite = true };
        internal Window Window { get; }
        internal Button Other { get; } = new();
        /// <summary>A dialog of AL is open, so the window drops the input of the terminal.</summary>
        internal bool Blocked { get; set; }
        internal Func<string, Task> Write { get; set; }
        internal int Menus { get; private set; }
        internal IPointer? Pointer { get; private set; }

        internal Fixture()
        {
            Write = _ => Task.CompletedTask;
            View.Input += text =>
            {
                if (Blocked) return Task.CompletedTask;
                Sent.Add(text);
                return Write(text);
            };
            View.ButtonsReleased += text => { Sent.Add(text); return Write(text); };
            View.OpenTarget = Opened.Add;
            View.ContextRequested += (_, _) => Menus++;
            View.AddHandler(InputElement.PointerPressedEvent, (_, e) => Pointer = e.Pointer, handledEventsToo: true);
            View.Height = 200;
            Window = new Window { Width = 400, Height = 200 };
            // The dialogs of AL need their host as the content of the window.
            Window.Content = new AlDialogHost(Window, new StackPanel { Children = { View, Other } });
            Window.Show();
            state = (AttachmentState)typeof(SessionController)
                .GetField("state", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(controller)!;
            state.Reset(session);
        }

        internal void Show(TerminalMouse mode, bool alternate = false, string[]? rows = null, string[]? history = null,
            TerminalLink[]? links = null, bool applicationCursor = false)
        {
            var frame = new TerminalFrame(++offset, 40, 8, 0, 0, true, alternate, false,
                (rows ?? ["alpha", "beta"]).Select((text, y) => new TerminalRun(y, 0, text, 0xCDD8E3, 0x15191F)).ToArray(),
                history ?? [], applicationCursor);
            state.Apply(new(session, frame, Signals: new(new(0, mode, true), links)));
            View.ShowLive(controller);
            Render();
        }

        /// <summary>Another window takes control of the same terminal.</summary>
        internal void LoseControl()
        {
            session = session with { Epoch = session.Epoch + 1 };
            state.Reset(session);
            Show(TerminalMouse.Buttons, alternate: true);
        }

        internal void Render()
        {
            Dispatcher.UIThread.RunJobs();
            using var image = Window.CaptureRenderedFrame();
        }

        internal static Point At(int column, int row) => new(8 + column * 9 + 4, 8 + row * 19 + 9);

        internal void Click(int column, int row, RawInputModifiers modifiers = RawInputModifiers.None,
            MouseButton button = MouseButton.Left)
        {
            Window.MouseMove(At(column, row), modifiers);
            Window.MouseDown(At(column, row), button, modifiers);
            Window.MouseUp(At(column, row), button, modifiers);
        }

        internal void Drag(Point from, Point to, RawInputModifiers modifiers = RawInputModifiers.None)
        {
            Window.MouseMove(from, modifiers);
            Window.MouseDown(from, MouseButton.Left, modifiers);
            Window.MouseMove(to, modifiers | RawInputModifiers.LeftMouseButton);
            Window.MouseUp(to, MouseButton.Left, modifiers);
        }

        internal void Expect(string label, params string[] writes)
        {
            Check(Sent.SequenceEqual(writes),
                label + " sent " + string.Join(" + ", Sent).Replace("\u001b", "ESC"));
            Sent.Clear();
        }

        internal void Press(Key key, PhysicalKey physical, RawInputModifiers modifiers = RawInputModifiers.None)
        {
            Window.KeyPress(key, modifiers, physical, "");
            Window.KeyRelease(key, modifiers, physical, "");
        }

        public void Dispose()
        {
            Window.Close();
            controller.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
    }

    private static void CheckProgramMouse()
    {
        using var it = new Fixture();
        var view = it.View;
        it.Show(TerminalMouse.None);
        it.Drag(Fixture.At(0, 0), Fixture.At(3, 0));
        Check(view.HasSelection, "a drag selects without a mouse mode");
        it.Expect("no mouse mode");

        it.Show(TerminalMouse.Motion, alternate: true);
        it.Window.MouseMove(Fixture.At(2, 1));
        it.Expect("motion", "\e[<35;3;2M");
        it.Window.MouseDown(Fixture.At(2, 1), MouseButton.Left);
        it.Window.MouseMove(Fixture.At(4, 1), RawInputModifiers.LeftMouseButton);
        it.Window.MouseUp(Fixture.At(4, 1), MouseButton.Left);
        it.Expect("press, drag and release", "\e[<0;3;2M", "\e[<32;5;2M", "\e[<0;5;2m");
        Check(!view.HasSelection && view.IsFocused && view.Feedback.Text is null, "no selection and no hint");

        it.Click(1, 0, button: MouseButton.Right);
        it.Expect("right click", "\e[<35;2;1M", "\e[<2;2;1M", "\e[<2;2;1m");
        Check(it.Menus == 0, "the program's right click opens no menu");
        it.Click(1, 0, Shift, MouseButton.Right);
        it.Expect("shift right click");
        Check(it.Menus == 1, "Shift keeps AL's menu");

        it.Drag(Fixture.At(0, 0), Fixture.At(3, 0), Shift);
        Check(view.HasSelection, "Shift drag selects");
        it.Expect("Shift drag");

        it.Show(TerminalMouse.Drag, alternate: true);
        it.Drag(Fixture.At(0, 0), Fixture.At(20, 1));
        it.Expect("drag over many cells", "\e[<0;1;1M", "\e[<32;21;2M", "\e[<0;21;2m");
        it.Show(TerminalMouse.Drag, alternate: true);
        Check(view.Feedback.Text == "Hold Shift to select text", "hint after a long drag, also when the program redraws");
        view.Feedback.Reset();
        it.Drag(Fixture.At(0, 0), Fixture.At(20, 1));
        Check(view.Feedback.Text is null, "the hint shows once for a pane");
        it.Sent.Clear();

        it.Window.MouseDown(Fixture.At(1, 1), MouseButton.Left);
        it.Window.MouseMove(new(900, 900), RawInputModifiers.LeftMouseButton);
        it.Window.MouseUp(new(900, 900), MouseButton.Left);
        it.Expect("release outside", "\e[<0;2;2M", "\e[<32;40;8M", "\e[<0;40;8m");

        it.Window.MouseDown(Fixture.At(1, 1), MouseButton.Left);
        it.Pointer!.Capture(null);
        it.Expect("capture lost", "\e[<0;2;2M", "\e[<0;2;2m");
        it.Window.MouseUp(Fixture.At(1, 1), MouseButton.Left);
        it.Expect("the button is released only once");

        it.Window.MouseDown(Fixture.At(1, 1), MouseButton.Left);
        it.Other.Focus();
        it.Expect("focus lost", "\e[<0;2;2M", "\e[<0;2;2m");
        it.Window.MouseUp(Fixture.At(1, 1), MouseButton.Left);

        it.Window.MouseDown(Fixture.At(1, 1), MouseButton.Left);
        it.Blocked = true;
        it.Other.Focus();
        it.Blocked = false;
        it.Expect("focus lost to a dialog", "\e[<0;2;2M", "\e[<0;2;2m");
        it.Window.MouseUp(Fixture.At(1, 1), MouseButton.Left);

        // A pane becomes the writer when it gets the focus, and the click that focused it is reported too.
        it.Other.Focus();
        view.CanWrite = false;
        view.GotFocus += (_, _) => view.CanWrite = true;
        it.Click(1, 1);
        it.Expect("click into an inactive pane", "\e[<0;2;2M", "\e[<0;2;2m");
    }

    private static void CheckWheel()
    {
        using var it = new Fixture();
        var view = it.View;
        var history = Enumerable.Repeat("old", 30).ToArray();
        void Wheel(double delta, RawInputModifiers modifiers = RawInputModifiers.None) =>
            it.Window.MouseWheel(Fixture.At(2, 1), new(0, delta), modifiers);

        it.Show(TerminalMouse.Buttons, history: history);
        Wheel(1);
        Wheel(-2);
        it.Expect("wheel to the program", "\e[<64;3;2M", "\e[<65;3;2M", "\e[<65;3;2M");
        Check(!view.IsScrolledBack, "the program's wheel does not scroll");
        Wheel(1, Shift);
        Check(view.IsScrolledBack, "Shift wheel scrolls");
        it.Expect("Shift wheel");

        // Scrolled back, the screen is not the program's.
        it.Click(1, 0);
        it.Drag(Fixture.At(0, 0), Fixture.At(3, 0));
        Check(view.HasSelection, "selection while scrolled back");
        Wheel(1);
        it.Expect("scrolled back");
        view.ScrollToBottom();

        view.CanWrite = false;
        it.Drag(Fixture.At(0, 0), Fixture.At(3, 0));
        Check(view.HasSelection, "an observer selects");
        Wheel(1);
        Check(view.IsScrolledBack, "an observer scrolls");
        it.Expect("observer");
        view.ScrollToBottom();
        view.CanWrite = true;

        it.Show(TerminalMouse.None, alternate: true);
        Wheel(1);
        it.Expect("wheel as arrows", "\e[A\e[A\e[A");
        it.Show(TerminalMouse.None, alternate: true, applicationCursor: true);
        Wheel(-1);
        it.Expect("application cursor", "\eOB\eOB\eOB");
        Wheel(1, Shift);
        view.CanWrite = false;
        Wheel(1);
        it.Expect("no arrows with Shift or for an observer");
    }

    private static void CheckLinks()
    {
        using var it = new Fixture();
        var view = it.View;
        string[] rows = ["go https://a.example/x now", "file:///c:/windows", "https://bank.example"];
        TerminalLink[] links = [new(1, 0, 18, "file:///c:/windows"), new(2, 0, 20, "https://evil.example/")];
        it.Show(TerminalMouse.Motion, rows: rows, links: links);
        view.Focus();

        it.Window.MouseMove(Fixture.At(6, 0), Control);
        Check(view.HoveredTarget == "https://a.example/x", "Ctrl hover shows the target");
        it.Window.KeyRelease(Key.LeftCtrl, RawInputModifiers.None, PhysicalKey.ControlLeft, "");
        Check(view.HoveredTarget is null, "released Ctrl ends the hover");
        it.Window.KeyPress(Key.LeftCtrl, Control, PhysicalKey.ControlLeft, "");
        Check(view.HoveredTarget == "https://a.example/x", "Ctrl without a movement");
        it.Window.MouseMove(Fixture.At(1, 1), Control);
        Check(view.HoveredTarget is null, "a refused address is not offered");
        Capture(it, Fixture.At(6, 0));
        it.Sent.Clear();

        it.Click(6, 0, Control);
        Check(it.Opened.SequenceEqual(["https://a.example/x"]), "Ctrl+click opens the target");
        it.Sent.RemoveAll(text => text.StartsWith("\e[<51;", StringComparison.Ordinal));
        it.Expect("a link click is not reported");

        it.Click(1, 1, Control);
        Check(it.Opened.Count == 1 && view.Feedback.Text!.StartsWith("LINK NOT OPENED", StringComparison.Ordinal),
            "a refused address opens nothing");
        _ = view.CopyLinkAsync(new("file:///c:/windows", "text", new(new(1, 0), new(1, 3)), true));
        Check(view.Feedback.Text!.StartsWith("LINK NOT COPIED", StringComparison.Ordinal), "a refused address is not copied");
        it.Click(2, 2, Control);
        it.Render();
        Check(it.Opened.Count == 1 && AlDialogHost.For(it.Window).IsOpen, "another address asks first");
        AlDialogHost.For(it.Window).Cancel();
        Dispatcher.UIThread.RunJobs();
        Check(it.Opened.Count == 1, "cancel opens nothing");

        view.CanWrite = false;
        it.Click(6, 0, Control);
        Check(it.Opened.Count == 2, "an observer opens links");
        it.Click(6, 0, button: MouseButton.Right);
        Check(view.ContextLink?.Address == "https://a.example/x", "link under the right click");
    }

    private static void Capture(Fixture it, Point link)
    {
        it.Window.MouseMove(link, Control);
        it.Render();
        if (Environment.GetEnvironmentVariable("AL_LINK_EVIDENCE") is not { Length: > 0 } directory) return;
        using var image = it.Window.CaptureRenderedFrame()!;
        image.Save(Path.Combine(Directory.CreateDirectory(directory).FullName, "hovered-link.png"));
    }

    private static void CheckSlowProgram()
    {
        using var it = new Fixture();
        it.Show(TerminalMouse.Motion, alternate: true);
        TaskCompletionSource? gate = null;
        it.Write = _ => (gate = new()).Task;
        void Finish() { gate!.SetResult(); Dispatcher.UIThread.RunJobs(); }

        it.Window.MouseMove(Fixture.At(1, 0));
        for (var column = 2; column < 12; column++) it.Window.MouseMove(Fixture.At(column, 0));
        it.Expect("one movement is written at a time", "\e[<35;2;1M");
        Finish();
        it.Expect("only the latest movement waits", "\e[<35;12;1M");

        it.Window.MouseDown(Fixture.At(11, 0), MouseButton.Left);
        it.Window.MouseMove(Fixture.At(13, 0), RawInputModifiers.LeftMouseButton);
        it.Window.MouseUp(Fixture.At(13, 0), MouseButton.Left);
        it.Window.MouseWheel(Fixture.At(13, 0), new(0, 1));
        it.Expect("waiting behind the movement");
        Finish();
        it.Expect("press, release and wheel arrive in order", "\e[<0;12;1M\e[<0;14;1m\e[<64;14;1M");

        it.Click(3, 0);
        it.Window.KeyTextInput("x");
        it.Expect("typed text follows the reports before it", "\e[<0;4;1M\e[<0;4;1m", "x");
    }

    private static void CheckPaste()
    {
        using var it = new Fixture();
        var view = it.View;
        it.Show(TerminalMouse.Buttons, alternate: true);
        var text = new string('x', 20_000);
        List<string> written = [];
        TaskCompletionSource<bool>? gate = null;
        Task<bool> Write(string part)
        {
            written.Add(part);
            return (gate = new()).Task;
        }
        void Finish(bool success) { gate!.SetResult(success); Dispatcher.UIThread.RunJobs(); }

        view.Focus();
        var paste = TerminalPaste.SendAsync(view, text, true, Write);
        Check(view.Pasting && view.Feedback.Text == "PASTING 0% · ESC CANCELS", "progress");
        it.Window.KeyTextInput("y");
        it.Press(Key.Enter, PhysicalKey.Enter);
        it.Click(1, 0);
        it.Expect("nothing lands inside a paste");
        Check(view.Feedback.Text == "PASTE IN PROGRESS · ESC CANCELS", "typing is refused");
        Finish(true);
        Check(view.Feedback.Text == "PASTING 33% · ESC CANCELS" && written.Count == 2, "next part");
        it.Press(Key.Escape, PhysicalKey.Escape);
        Finish(true);
        Check(written.Count == 3 && written[2] == "\e[201~", "cancel closes the bracket and writes no more");
        Finish(true);
        Check(paste.IsCompletedSuccessfully && !view.Pasting &&
            view.Feedback.Text == "PASTE CANCELLED · THE REST WAS NOT SENT", "cancelled paste");
        it.Expect("the mouse waited for the paste", "\e[<0;2;1M\e[<0;2;1m");

        written.Clear();
        paste = TerminalPaste.SendAsync(view, text, false, Write);
        Finish(true);
        Finish(false);
        Check(paste.IsCompletedSuccessfully && written.Count == 2 &&
            view.Feedback.Text == "PASTE FAILED · THE REST WAS NOT SENT", "a failed write stops the paste");

        written.Clear();
        paste = TerminalPaste.SendAsync(view, text, true, Write);
        Finish(true);
        it.Show(TerminalMouse.Buttons, alternate: true);
        Check(view.Feedback.Text == "PASTING 33% · ESC CANCELS", "a redraw keeps the progress");
        it.LoseControl();
        Finish(false);
        Finish(false);
        Check(paste.IsCompletedSuccessfully && view.Feedback.Text == "PASTE STOPPED · THE REST WAS NOT SENT",
            "a paste that lost its terminal says so");

        written.Clear();
        paste = TerminalPaste.SendAsync(view, "a\nb", false, part => Task.FromException<bool>(new IOException("gone")));
        Check(paste.Result is IOException && view.Feedback.Text == "PASTE FAILED", "a single write that throws");
        paste = TerminalPaste.SendAsync(view, "a\nb", false, part => Task.FromResult(true));
        Check(paste.Result is null && view.Feedback.Text == "✓ 2 LINES PASTED", "a short paste as before");
    }

    private static void Check(bool success, string label)
    {
        if (!success) throw new InvalidOperationException(label);
    }
}
