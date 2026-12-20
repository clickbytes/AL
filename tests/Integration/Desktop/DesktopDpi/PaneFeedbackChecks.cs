using AL.Desktop;
using AL.Session.Contracts;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;

internal static class PaneFeedbackChecks
{
    internal static void Run()
    {
        var terminal = new TerminalView { CanWrite = true };
        var footer = new PaneFooter { IsVisible = true };
        footer.Bind(terminal.Feedback);
        footer.SetTheme(TerminalTheme.Carbon);
        var window = new Window { Width = 320, Height = 200, Content = new DockPanel { Children = { footer, terminal } } };
        window.Show();
        try
        {
            var label = footer.GetVisualDescendants().OfType<TextBlock>().Single(b => b.Name == "PaneStatus");
            void Expect(string? text)
            {
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                if (label.Text != text || label.IsEffectivelyVisible != (text != null) ||
                    text != null && (label.Bounds.Width <= 0 || label.Bounds.Right > footer.Bounds.Width))
                    throw new Exception($"Expected '{text}', got '{label.Text}' at {label.Bounds}");
            }
            void Capture(string name)
            {
                if (Environment.GetEnvironmentVariable("AL_FEEDBACK_EVIDENCE") is not { Length: > 0 } directory) return;
                using var image = new Avalonia.Media.Imaging.RenderTargetBitmap(
                    new PixelSize((int)window.ClientSize.Width, (int)window.ClientSize.Height));
                image.Render(window);
                image.Save(Path.Combine(Directory.CreateDirectory(directory).FullName, name + ".png"));
            }
            void Press(Key key, RawInputModifiers modifiers, PhysicalKey physical)
            {
                window.KeyPress(key, modifiers, physical, "");
                window.KeyRelease(key, modifiers, physical, "");
            }
            var frame = new TerminalFrame(1, 32, 8, 0, 0, true, false, false,
                [new TerminalRun(0, 0, "alpha", 0xCDD8E3, 0x15191F), new TerminalRun(1, 0, "beta", 0xCDD8E3, 0x15191F)], ["previous"]);
            terminal.Show(frame);
            string? input = null;
            terminal.Input += value => { input = value; return Task.CompletedTask; };
            Expect(null);
            var first = new Point(10, 11);
            var last = new Point(38, 31);
            window.MouseMove(first);
            window.MouseDown(first, MouseButton.Left);
            window.MouseMove(new Point(47, 11));
            Expect("5 CHARS SELECTED");
            window.MouseMove(last);
            window.MouseUp(last, MouseButton.Left);
            Expect("2 LINES SELECTED");
            Press(Key.C, RawInputModifiers.Control, PhysicalKey.C);
            Expect("✓ 2 LINES COPIED");
            Capture("copied");
            window.Width = 680;
            Expect("✓ 2 LINES COPIED");
            if (input != null || window.Clipboard!.TryGetTextAsync().GetAwaiter().GetResult() != "alpha" + Environment.NewLine + "beta")
                throw new Exception("Copy changed terminal input or clipboard contents.");
            using (var wait = new CancellationTokenSource(2200))
                Dispatcher.UIThread.MainLoop(wait.Token);
            Expect("2 LINES SELECTED");
            Capture("selected");
            Press(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape);
            Expect(null);
            Press(Key.C, RawInputModifiers.Control, PhysicalKey.C);
            if (input != "\u0003") throw new Exception("Ctrl+C did not reach the shell.");
            Press(Key.PageUp, RawInputModifiers.Shift, PhysicalKey.PageUp);
            Expect("↑ 1 LINE ABOVE");
            terminal.Show(frame with { Offset = 2, History = ["previous", "alpha"] });
            Expect("↑ 2  ·  ↓ 1 NEW LINE");
            Capture("history");
            terminal.Show(frame with { Offset = 3, History = ["alpha", "beta"] });
            Expect("↑ 2  ·  ↓ NEW OUTPUT");
            Press(Key.PageDown, RawInputModifiers.Shift, PhysicalKey.PageDown);
            Expect(null);
            // Exercise a long synthetic history without changing the host retention policy.
            terminal.Show(frame with { Offset = 4, History = Enumerable.Repeat("row", 286).ToArray() });
            int pages = 1 + 286 / terminal.GridSize.Rows;
            for (int i = 0; i < pages; i++) Press(Key.PageUp, RawInputModifiers.Shift, PhysicalKey.PageUp);
            Expect("↑ 286 LINES ABOVE");
            window.MouseMove(first);
            window.MouseDown(first, MouseButton.Left);
            for (int i = 0; i < pages; i++) Press(Key.PageDown, RawInputModifiers.Shift, PhysicalKey.PageDown);
            window.MouseMove(last);
            window.MouseUp(last, MouseButton.Left);
            Expect("288 LINES SELECTED");
            Press(Key.C, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.C);
            Expect("✓ 288 LINES COPIED");
            if (window.Clipboard!.TryGetTextAsync().GetAwaiter().GetResult()!.Split('\n').Length != 288)
                throw new Exception("Long selection did not match the clipboard.");
            Capture("long-copy");
            Press(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape);
            Console.WriteLine("PASS 288-row synthetic scroll selection and Ctrl+Shift+C");
            var feedback = terminal.Feedback;
            var old = feedback.Begin();
            feedback.Pasted(feedback.Begin(), "a\nb", true);
            feedback.Complete(old, "COPY FAILED", true);
            Expect("✓ 2 LINES PASTED");
            feedback.Pasted(feedback.Begin(), "x", false);
            Expect("PASTE UNCONFIRMED");
            var pending = feedback.Begin();
            terminal.Show(null);
            feedback.Pasted(pending, "x", true);
            Expect(null);
            terminal.Show(frame);
            terminal.CanWrite = false;
            Press(Key.PageUp, RawInputModifiers.Shift, PhysicalKey.PageUp);
            if (!terminal.IsScrolledBack) throw new Exception("Expected history before Scroll to bottom.");
            terminal.ScrollToBottom();
            if (terminal.IsScrolledBack) throw new Exception("Scroll to bottom did not return to live output.");
            terminal.SelectLoadedText();
            if (!terminal.HasSelection) throw new Exception("Select loaded text did not select.");
            terminal.CopySelectionAsync().GetAwaiter().GetResult();
            var copied = window.Clipboard!.TryGetTextAsync().GetAwaiter().GetResult();
            if (copied?.TrimEnd() != string.Join(Environment.NewLine, "previous", "alpha", "beta"))
                throw new Exception("Select loaded text lost history or visible rows.");
            terminal.Paste += () => throw new Exception("Read-only paste reached the writer.");
            terminal.RequestPasteAsync().GetAwaiter().GetResult();
            terminal.Show(frame with { Alternate = true });
            terminal.SelectLoadedText();
            terminal.CopySelectionAsync().GetAwaiter().GetResult();
            if (window.Clipboard!.TryGetTextAsync().GetAwaiter().GetResult()?.TrimEnd() != "alpha" + Environment.NewLine + "beta")
                throw new Exception("Alternate buffer selection leaked main history.");
            Console.WriteLine("PASS pane drag, clipboard, expiry, Escape, Ctrl+C, scroll, output, paste and stale notices");
        }
        finally { window.Close(); }
        ResourceGraphChecks();
    }

    // Sparklines follow the setting and the footer width, so narrow panes keep them only when they fit.
    private static void ResourceGraphChecks()
    {
        var footer = new PaneFooter { IsVisible = true, ShowResourceGraphs = true };
        footer.Bind(new TerminalView { CanWrite = false }.Feedback);
        footer.SetTheme(TerminalTheme.Carbon);
        var window = new Window { Width = 400, Height = 120, Content = new DockPanel { Children = { footer } } };
        window.Show();
        try
        {
            void Measure(double width, bool graphs, bool expected)
            {
                footer.ShowResourceGraphs = graphs;
                footer.Width = width;
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var sparklines = footer.GetVisualDescendants().OfType<FooterSparkline>().ToArray();
                if (sparklines.Length != 2 || sparklines.Any(graph => graph.IsVisible != expected))
                    throw new Exception($"Expected graphs visible={expected} at width {width} with graphs={graphs}; " +
                        $"got {string.Join(", ", sparklines.Select(graph => graph.IsVisible))} at {footer.Bounds}");
            }
            Measure(300, graphs: true, expected: true);
            Measure(200, graphs: true, expected: false);
            Measure(300, graphs: false, expected: false);
            Measure(300, graphs: true, expected: true);
            Console.WriteLine("PASS footer resource graphs follow the setting and a 240 px width threshold");
        }
        finally { window.Close(); }
    }
}
