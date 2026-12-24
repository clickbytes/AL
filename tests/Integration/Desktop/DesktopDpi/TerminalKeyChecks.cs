using System.Reflection;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using AL.Session.Contracts;

namespace AL.Desktop;

internal static class TerminalKeyChecks
{
    private const KeyModifiers AltGr = KeyModifiers.Control | KeyModifiers.Alt;

    internal static void Run()
    {
        var sent = new List<string>();
        // Not the layout of this machine: a key without a symbol falls back to the US keyboard.
        var view = new TerminalView { CanWrite = true, LayoutCharacter = (_, _) => null };
        view.Input += text => { sent.Add(text); return Task.CompletedTask; };
        var window = new Window { Content = view, Width = 400, Height = 200 };
        window.Show();
        view.Focus();
        Dispatcher.UIThread.RunJobs();
        var controller = new SessionController();
        try
        {
            Keys(view, sent, 0);
            // The program's flags come from the attachment the view shows, without a new frame.
            var state = (AttachmentState)typeof(SessionController)
                .GetField("state", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(controller)!;
            var session = new SessionInfo(Guid.NewGuid(), "pwsh", 1, 1, 1, true, false);
            state.Reset(session);
            view.ShowLive(controller);
            state.Apply(new(session, null, Signals: new(new(1, TerminalMouse.None, false))));
            Keys(view, sent, 1);
            state.Reset(session);
            Press(view, sent, Key.Enter, KeyModifiers.Shift, null, "\r");

            view.CanWrite = false;
            Press(view, sent, Key.B, KeyModifiers.Alt, null);
            Press(view, sent, Key.A, AltGr, "ą");
        }
        finally
        {
            window.Close();
            controller.DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
        Console.WriteLine("PASS terminal key events: AltGr text once, Alt letters once, window keys left alone");
    }

    private static void Keys(TerminalView view, List<string> sent, int flags)
    {
        view.Show(new TerminalFrame(1, 80, 24, 0, 0, true, false, false, [], []));
        // Polish AltGr letters, including C which is Copy with Control alone, and German AltGr symbols.
        foreach (var (key, text) in new[] { (Key.A, "ą"), (Key.C, "ć"), (Key.E, "ę"), (Key.L, "ł"), (Key.N, "ń"),
            (Key.O, "ó"), (Key.S, "ś"), (Key.X, "ź"), (Key.Z, "ż"), (Key.V, "@"), (Key.Q, "@"), (Key.E, "€"),
            (Key.D7, "{"), (Key.D0, "}"), (Key.D8, "["), (Key.D9, "]"), (Key.OemMinus, "\\"), (Key.OemPlus, "~") })
        {
            view.SelectLoadedText();
            if (!view.HasSelection) throw new InvalidOperationException("The AltGr check needs a selection.");
            Press(view, sent, key, AltGr, text, text);
            Press(view, sent, key, AltGr | KeyModifiers.Shift, text.ToUpperInvariant(), text.ToUpperInvariant());
        }
        // A dead key sends nothing until the letter completes it.
        Press(view, sent, Key.DeadCharProcessed, KeyModifiers.None, null);
        Press(view, sent, Key.A, KeyModifiers.None, "â", "â");

        // Each press and each repeat sends once. The platform types nothing after a handled key.
        for (var repeat = 0; repeat < 2; repeat++)
            Press(view, sent, Key.B, KeyModifiers.Alt, "b", flags == 0 ? "\u001bb" : "\u001b[98;3u");
        Press(view, sent, Key.B, KeyModifiers.Alt | KeyModifiers.Shift, "B", flags == 0 ? "\u001bB" : "\u001b[98;4u");
        Press(view, sent, Key.Enter, KeyModifiers.Shift, null, flags == 0 ? "\r" : "\u001b[13;2u");
        Press(view, sent, Key.Up, KeyModifiers.Control, null, "\u001b[1;5A");
        Press(view, sent, Key.Space, KeyModifiers.Control, " ", flags == 0 ? "\0" : "\u001b[32;5u");
        Press(view, sent, Key.F4, KeyModifiers.Alt, null);
        Press(view, sent, Key.Space, KeyModifiers.Alt, null);

        // Windows gives no symbol while Control is held, or a control character.
        Press(view, sent, Key.OemOpenBrackets, KeyModifiers.Control, null, flags == 0 ? "\u001b" : "\u001b[91;5u",
            "\u001b");
        Press(view, sent, Key.OemQuestion, KeyModifiers.Control, null, flags == 0 ? "\u001f" : "\u001b[47;5u");
        Press(view, sent, Key.OemPeriod, KeyModifiers.Alt, ".", flags == 0 ? "\u001b." : "\u001b[46;3u", ".");
        // The symbol of the press wins over the US key.
        Press(view, sent, Key.OemQuestion, KeyModifiers.Alt, "#", flags == 0 ? "\u001b#" : "\u001b[35;3u", "#");
        // The text size shortcuts come first.
        var sizes = 0;
        Action<TerminalTextSizeAction> count = _ => sizes++;
        view.TextSizeActionRequested += count;
        foreach (var key in new[] { Key.OemPlus, Key.OemMinus, Key.D0 })
            Press(view, sent, key, KeyModifiers.Control, null);
        view.TextSizeActionRequested -= count;
        if (sizes != 3) throw new InvalidOperationException($"Text size shortcuts ran {sizes} times.");
    }

    // Windows raises text input only for a key press that nothing handled.
    private static void Press(TerminalView view, List<string> sent, Key key, KeyModifiers modifiers, string? typed,
        string? expected = null, string? symbol = null)
    {
        sent.Clear();
        var down = new KeyEventArgs
        {
            RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = modifiers, KeySymbol = symbol
        };
        view.RaiseEvent(down);
        if (!down.Handled && typed is not null)
            view.RaiseEvent(new TextInputEventArgs { RoutedEvent = InputElement.TextInputEvent, Text = typed });
        if (!sent.SequenceEqual(expected is null ? [] : [expected]))
            throw new InvalidOperationException($"{modifiers} {key} sent {string.Join(" + ", sent).Replace("\u001b", "ESC")}.");
    }
}
