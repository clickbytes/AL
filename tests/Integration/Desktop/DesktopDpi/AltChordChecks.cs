using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace AL.Desktop;

// Alt chords arrive as the pressed key with the Alt modifier, so the window shortcuts can match them.
internal static class AltChordChecks
{
    internal static void Run()
    {
        var shortcuts = ShortcutSelection.From(DesktopPreferences.Default);
        var view = new TerminalView { CanWrite = true };
        var sent = new List<string>();
        view.Input += text => { sent.Add(text); return Task.CompletedTask; };
        var window = new Window { Content = view, Width = 400, Height = 200 };
        ShortcutAction? matched = null;
        window.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (WorkspaceShortcuts.TypesText(e.Key, e.KeyModifiers, (key, _) => key == Key.D7) ||
                !WorkspaceShortcuts.TryPaneAction(shortcuts, e.Key, e.KeyModifiers, out var action)) return;
            matched = action;
            e.Handled = true;
        }, RoutingStrategies.Tunnel);
        window.Show();
        try
        {
            view.Focus();
            Dispatcher.UIThread.RunJobs();
            Check(Key.Left, PhysicalKey.ArrowLeft, RawInputModifiers.Alt, "pane.focus.direction", "left");
            Check(Key.OemPlus, PhysicalKey.Equal, RawInputModifiers.Alt | RawInputModifiers.Shift, "pane.split.right", null);
            Check(Key.D2, PhysicalKey.Digit2, RawInputModifiers.Control | RawInputModifiers.Alt, "screen.select", "2");
            // The layout types a character with AltGr and 7, so the window leaves it to the program.
            Check(Key.D7, PhysicalKey.Digit7, RawInputModifiers.Control | RawInputModifiers.Alt, null, null);
        }
        finally { window.Close(); }
        CheckSinglePane();
        Console.WriteLine("PASS Alt chords reach the window; AltGr digits and single-pane Alt+Arrow reach the program");

        void Check(Key key, PhysicalKey physical, RawInputModifiers modifiers, string? id, string? variant)
        {
            matched = null;
            window.KeyPress(key, modifiers, physical, "");
            window.KeyRelease(key, modifiers, physical, "");
            Dispatcher.UIThread.RunJobs();
            if (matched?.Id != id || matched?.Variant != variant)
                throw new InvalidOperationException($"{modifiers} {key} matched {matched?.Key ?? "nothing"}.");
        }
    }

    private static void CheckSinglePane()
    {
        var window = new TerminalWindow(true) { Width = 900, Height = 500 };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            var left = false;
            window.Terminal.AddHandler(InputElement.KeyDownEvent, (_, e) => left |= e.Key == Key.Left && !e.Handled,
                RoutingStrategies.Tunnel, handledEventsToo: true);
            window.Terminal.RaiseEvent(new KeyEventArgs
            {
                RoutedEvent = InputElement.KeyDownEvent, Key = Key.Left, KeyModifiers = KeyModifiers.Alt
            });
            Dispatcher.UIThread.RunJobs();
            if (!left) throw new InvalidOperationException("Alt+Left of a single pane did not reach the program.");
        }
        finally { window.Close(); }
    }
}
