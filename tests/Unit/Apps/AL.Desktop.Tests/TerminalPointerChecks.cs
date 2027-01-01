using AL.Desktop;
using AL.Session.Contracts;
using Avalonia;
using Avalonia.Input;
using static TerminalCheckScreen;

internal static class TerminalPointerChecks
{
    private static readonly TerminalInputModes Buttons = new(0, TerminalMouse.Buttons, true);

    internal static void Run()
    {
        var it = new Fixture();
        CheckProgramMouse(it);
        CheckWheel(it);
        CheckSelectionDrag(it);
        CheckRightClick(it);
        Console.WriteLine("PASS terminal pointer: program mouse, capture, wheel, selection drag and right click paste");
    }

    private static void CheckProgramMouse(Fixture it)
    {
        // Without a program that asked for it the mouse is AL's.
        Same(false, it.Button(PointerUpdateKind.LeftButtonPressed, 2, 1));
        Same("", it.Log());

        it.Modes = Buttons;
        Same(true, it.Button(PointerUpdateKind.LeftButtonPressed, 2, 1));
        Same("focus, capture, send \e[<0;3;2M", it.Log());
        Same(true, it.Button(PointerUpdateKind.LeftButtonReleased, 2, 1));
        Same("send \e[<0;3;2m, release", it.Log());

        // Shift keeps the mouse, and a reader has none to give.
        Same(false, it.Button(PointerUpdateKind.LeftButtonPressed, 2, 1, KeyModifiers.Shift));
        it.CanWrite = false;
        Same(false, it.Button(PointerUpdateKind.LeftButtonPressed, 2, 1));
        Same("focus", it.Log());
        it.CanWrite = true;

        // A lost capture releases what the program sees as pressed, but not inside a paste.
        it.Button(PointerUpdateKind.RightButtonPressed, 0, 0);
        it.Log();
        it.Pointer.ReleaseButtons();
        Same("released \e[<2;1;1m", it.Log());
        it.Pointer.ReleaseButtons();
        Same("", it.Log());
        it.Button(PointerUpdateKind.MiddleButtonPressed, 0, 0);
        it.Log();
        it.Pasting = true;
        it.Pointer.ReleaseButtons();
        Same("", it.Log());
        it.Pasting = false;
        Same("\e[<1;1;1m", it.Outbox.Take());
    }

    private static void CheckWheel(Fixture it)
    {
        var textSize = new Action<TerminalTextSizeAction>(action => it.Events.Add(action.ToString()));
        it.Pointer.Wheel(new Vector(0, 1), KeyModifiers.None, At(0, 0), textSize);
        Same("send \e[<64;1;1M", it.Log());

        // On the alternate screen of a program without mouse the wheel stands for arrow keys.
        it.Modes = TerminalInputModes.Default;
        it.Surface.Frame = Frame(1, [], true, "editor");
        it.Pointer.Wheel(new Vector(0, -1), KeyModifiers.None, At(0, 0), textSize);
        Same("type \e[B\e[B\e[B", it.Log());

        // On the normal screen it scrolls, sideways too while Shift is down.
        it.Surface.Frame = Frame(2, History(20), false, "prompt");
        it.Pointer.Wheel(new Vector(0, 1), KeyModifiers.None, At(0, 0), textSize);
        Same(3, it.Scrollback.Offset);
        it.Pointer.Wheel(new Vector(-1, 0), KeyModifiers.Shift, At(0, 0), textSize);
        Same(0, it.Scrollback.Offset);
        it.Modes = Buttons;
        it.Pointer.Wheel(new Vector(0, 1), KeyModifiers.Shift, At(0, 0), textSize);
        Same(3, it.Scrollback.Offset);
        // The view is above the live screen, so the program gets no mouse.
        Same(false, it.Button(PointerUpdateKind.LeftButtonPressed, 2, 1));
        it.Scrollback.ScrollToBottom();
        it.Events.Clear();

        // Ctrl changes the text size by whole notches.
        it.Pointer.Wheel(new Vector(0, 0.5), KeyModifiers.Control, At(0, 0), textSize);
        Same("", it.Log());
        it.Pointer.Wheel(new Vector(0, 1.5), KeyModifiers.Control, At(0, 0), textSize);
        Same("Increase, Increase", it.Log());
        it.Pointer.Wheel(new Vector(0, 0.5), KeyModifiers.Control, At(0, 0), textSize);
        it.Pointer.ForgetWheel();
        it.Pointer.Wheel(new Vector(0, 0.5), KeyModifiers.Control, At(0, 0), textSize);
        Same("", it.Log());
        it.Modes = TerminalInputModes.Default;
        it.Pointer.CtrlWheelZoom = false;
        it.Pointer.Wheel(new Vector(0, 1), KeyModifiers.Control, At(0, 0), textSize);
        Same(3, it.Scrollback.Offset);
        it.Scrollback.ScrollToBottom();
        it.Events.Clear();
    }

    private static void CheckSelectionDrag(Fixture it)
    {
        it.Surface.Frame = Frame(3, [], false, "alpha beta");
        var mouse = new object();
        it.Pointer.StartSelection(At(0, 0), 1, mouse);
        Same("capture", it.Log());
        it.Pointer.DragSelection(At(4, 0), new object());
        Same("alpha beta"[..1], it.Selection.Text);
        it.Pointer.DragSelection(At(4, 0), mouse);
        Same("alpha", it.Selection.Text);
        it.Selection.CopyOnSelect = true;
        it.Pointer.FinishSelection(mouse);
        Same("copy, release", it.Log());
        // The view reports the lost capture, and moves after it drag nothing.
        it.Pointer.EndSelection();
        it.Pointer.DragSelection(At(9, 0), mouse);
        Same("alpha", it.Selection.Text);

        it.Pointer.StartSelection(At(2, 0), 1, mouse);
        it.Pointer.FinishSelection(mouse);
        Same(false, it.Selection.Exists);
        Same("capture, release", it.Log());
        it.Pointer.EndSelection();

        // While a selection is dragged the program does not get the movements.
        it.Modes = Buttons with { Mouse = TerminalMouse.Motion };
        it.Pointer.StartSelection(At(0, 0), 1, mouse);
        it.Log();
        Same(false, it.Button(PointerUpdateKind.Other, 5, 0));
        Same("", it.Log());
        it.Pointer.EndSelection();
        // A movement without a button is reported, and AL still acts on it.
        Same(false, it.Button(PointerUpdateKind.Other, 6, 0));
        Same("send \e[<35;7;1M", it.Log());
        // A press for the program drops the selection.
        it.Button(PointerUpdateKind.LeftButtonPressed, 1, 0);
        Same(false, it.Selection.Exists);
        it.Button(PointerUpdateKind.LeftButtonReleased, 1, 0);
        it.Events.Clear();
    }

    private static void CheckRightClick(Fixture it)
    {
        Same(false, it.Pointer.IsPasteClick(MouseButton.Right, KeyModifiers.None));
        it.Pointer.RightClickPaste = true;
        Same(true, it.Pointer.IsPasteClick(MouseButton.Right, KeyModifiers.None));
        Same(false, it.Pointer.IsPasteClick(MouseButton.Right, KeyModifiers.Shift));
        Same(false, it.Pointer.IsPasteClick(MouseButton.Left, KeyModifiers.None));
        it.Pointer.PasteByRightClick();
        Same("paste", it.Log());
        it.CanWrite = false;
        it.Pointer.PasteByRightClick();
        Same("", it.Log());
        Same("Read-only", it.Feedback.Text);
        it.CanWrite = true;
    }

    private sealed class Fixture
    {
        internal List<string> Events { get; } = [];
        internal TerminalInputModes Modes { get; set; } = TerminalInputModes.Default;
        internal bool CanWrite { get; set; } = true;
        internal bool Pasting { get; set; }
        internal TerminalSurface Surface { get; } = new(() => { });
        internal TerminalSelection Selection { get; }
        internal PaneFeedback Feedback { get; } = new();
        internal TerminalScrollback Scrollback { get; }
        internal MouseOutbox Outbox { get; }
        internal TerminalPointer Pointer { get; }

        internal Fixture()
        {
            Selection = new(Surface);
            Scrollback = TerminalCheckScreen.Scrollback(Surface, Selection, Feedback);
            Outbox = new(report => Add("send " + report));
            Pointer = new(Surface, Selection, Scrollback, Outbox, Feedback, new TerminalPointerHooks
            {
                CanWrite = () => CanWrite,
                Pasting = () => Pasting,
                Modes = () => Modes,
                Focus = () => Events.Add("focus"),
                Capture = (_, take) => Events.Add(take ? "capture" : "release"),
                Type = keys => Add("type " + keys),
                Released = reports => Events.Add("released " + reports),
                Paste = () => Add("paste"),
                Copy = () => Add("copy"),
                Redraw = () => { }
            });
            Surface.Frame = Frame(1, [], false, "shell");
        }

        internal bool Button(PointerUpdateKind update, int column, int row,
            KeyModifiers modifiers = KeyModifiers.None) =>
            Pointer.ForProgram(update, At(column, row), modifiers, this);

        internal string Log()
        {
            var log = string.Join(", ", Events);
            Events.Clear();
            return log;
        }

        private Task Add(string text)
        {
            Events.Add(text);
            return Task.CompletedTask;
        }
    }
}
