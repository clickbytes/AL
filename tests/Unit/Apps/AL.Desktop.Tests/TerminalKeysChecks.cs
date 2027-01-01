using AL.Desktop;
using Avalonia.Input;
using static TerminalCheckScreen;

internal static class TerminalKeysChecks
{
    internal static void Run()
    {
        var it = new Keyboard();
        it.Surface.Frame = Frame(1, History(10), false, "live");
        Typing(it);
        Shortcuts(it);
        Paste(it);
        HeldPromptKeys(it);
        Console.WriteLine("PASS terminal keys: text, copy or interrupt, shortcuts, paste and held prompt keys");
    }

    private static void Typing(Keyboard it)
    {
        // A letter comes as text, not as a key.
        Same(true, it.Press(Key.Enter));
        Same("send \r", it.Log());
        Same(false, it.Press(Key.A, KeyModifiers.None, "a"));
        Same(true, it.Keys.Text("a"));
        Same(false, it.Keys.Text("\u0001"));
        Same("send a", it.Log());

        // Reports of the mouse that still wait go first.
        it.Outbox.Add("report");
        it.Keys.Text("z");
        Same("send report, send z", it.Log());

        it.CanWrite = false;
        it.Keys.Text("q");
        it.Press(Key.Insert, KeyModifiers.Shift);
        Same("", it.Log());
        it.CanWrite = true;
    }

    private static void Shortcuts(Keyboard it)
    {
        // Ctrl+C copies a selection, else it interrupts. Ctrl+Alt is AltGr and never copies.
        it.Press(Key.C, KeyModifiers.Control);
        Same("send \u0003", it.Log());
        it.Press(Key.C, KeyModifiers.Control | KeyModifiers.Shift);
        Same("copy", it.Log());
        it.Selection.SelectAll();
        it.Press(Key.C, KeyModifiers.Control);
        Same("copy", it.Log());
        Same(false, it.Press(Key.C, KeyModifiers.Control | KeyModifiers.Alt));
        Same("", it.Log());

        // Escape drops the selection first, and then it is a key of the program.
        it.Press(Key.Escape);
        Same(false, it.Selection.Exists);
        Same("redraw", it.Log());
        it.Press(Key.Escape);
        Same("send \u001b", it.Log());

        it.Press(Key.V, KeyModifiers.Control | KeyModifiers.Shift);
        it.Press(Key.Insert, KeyModifiers.Shift);
        Same("paste, paste", it.Log());
        it.Press(Key.OemPlus, KeyModifiers.Control);
        Same("size Increase", it.Log());
        it.Press(Key.OemPeriod, KeyModifiers.Control);
        Same("actions", it.Log());

        // Shift+Page Up moves by a screen, and typing goes back to the live screen.
        it.Press(Key.PageUp, KeyModifiers.Shift);
        Same(Rows, it.Scrollback.Offset);
        it.Keys.Text("b");
        Same(0, it.Scrollback.Offset);
        Same("send b", it.Log());
    }

    private static void Paste(Keyboard it)
    {
        using var cancel = new CancellationTokenSource();
        it.Outbox.Add("report");
        var paste = it.Keys.BeginPaste(cancel);
        Same("follow, send report", it.Log());
        Same(true, it.Keys.Pasting);
        it.Keys.Text("x");
        Same("", it.Log());
        Same("PASTE IN PROGRESS · ESC CANCELS", it.Feedback.Text);
        it.Press(Key.Escape);
        Same(true, cancel.IsCancellationRequested);
        Same("", it.Log());
        paste.Dispose();
        Same(false, it.Keys.Pasting);
        it.Keys.Text("y");
        Same("send y", it.Log());
    }

    // What is typed behind a prompt key waits with it, and the key itself reaches only a program without marks.
    private static void HeldPromptKeys(Keyboard it)
    {
        Same(false, it.Prompts.Keep("a"));
        var held = it.Prompts.StartHolding();
        it.Keys.Text("a");
        it.Prompts.Press(previous: true, "up");
        var after = it.Prompts.AfterHeldKeysAsync();
        Same(false, after.IsCompleted);
        Same("", it.Log());
        it.Prompts.Release(held, toProgram: false);
        Same("send a", it.Log());
        Same(true, after.GetAwaiter().GetResult());

        held = it.Prompts.StartHolding();
        it.Prompts.Press(previous: true, "up");
        it.Keys.Text("b");
        it.Prompts.Release(held, toProgram: true);
        it.Prompts.Release(held, toProgram: true);
        Same("send up, send b", it.Log());
    }

    private sealed class Keyboard
    {
        private readonly List<string> log = [];
        internal readonly TerminalSurface Surface = new(() => { });
        internal readonly TerminalSelection Selection;
        internal readonly TerminalScrollback Scrollback;
        internal readonly TerminalPromptJumps Prompts;
        internal readonly MouseOutbox Outbox;
        internal readonly PaneFeedback Feedback = new();
        internal readonly TerminalKeys Keys;
        internal bool CanWrite = true;

        internal Keyboard()
        {
            Selection = new(Surface);
            Scrollback = TerminalCheckScreen.Scrollback(Surface, Selection, Feedback);
            Outbox = new(Send);
            Prompts = new(Surface, Scrollback, Feedback, text => Keys!.TypeAsync(text));
            Keys = new(Surface, Selection, Scrollback, Prompts, Outbox, Feedback, new TerminalKeyHooks
            {
                CanWrite = () => CanWrite,
                Send = Send,
                Paste = () => () => Add("paste"),
                ContextActions = () => () => Add("actions"),
                TextSize = () => action => _ = Add("size " + action),
                CopySelection = () => Add("copy"),
                PageRows = () => Rows,
                FollowMouse = () => _ = Add("follow"),
                Redraw = () => _ = Add("redraw")
            })
            {
                // What the layout types on a key is not under test.
                LayoutCharacter = (_, _) => null
            };
        }

        internal bool Press(Key key, KeyModifiers modifiers = KeyModifiers.None, string? symbol = null) =>
            Keys.Press(key, modifiers, symbol);

        internal string Log()
        {
            var text = string.Join(", ", log);
            log.Clear();
            return text;
        }

        private Task Send(string text) => Add("send " + text);

        private Task Add(string entry)
        {
            log.Add(entry);
            return Task.CompletedTask;
        }
    }
}
