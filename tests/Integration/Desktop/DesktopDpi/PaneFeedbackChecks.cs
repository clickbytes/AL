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
        ShortHistoryGraphChecks();
        FirstPromptChecks();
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

    // A history that is too short for a line must look like no history, not like a dot or a bar.
    private static void ShortHistoryGraphChecks()
    {
        var graphs = new[] { new FooterSparkline(isCpu: true), new FooterSparkline(isCpu: false) };
        var window = new Window { Width = 100, Height = 60, Content = new StackPanel { Children = { graphs[0], graphs[1] } } };
        window.Show();
        try
        {
            var now = System.Diagnostics.Stopwatch.GetTimestamp();
            TerminalResourceSample At(int secondsAgo) =>
                new(now - secondsAgo * System.Diagnostics.Stopwatch.Frequency, 5000, 8UL << 20, 10000);
            foreach (var theme in TerminalTheme.All)
            foreach (var graph in graphs)
            {
                graph.SetColor(Avalonia.Media.Brush.Parse(theme.Accent));
                byte[] Draw(params TerminalResourceSample[] samples)
                {
                    graph.Update(samples);
                    Dispatcher.UIThread.RunJobs();
                    window.UpdateLayout();
                    using var image = new Avalonia.Media.Imaging.RenderTargetBitmap(new PixelSize(200, 120), new Vector(192, 192));
                    image.Render(window);
                    using var stream = new MemoryStream();
                    image.Save(stream);
                    return stream.ToArray();
                }
                var empty = Draw();
                if (!Draw(At(0)).SequenceEqual(empty) || !Draw(At(1), At(0)).SequenceEqual(empty))
                    throw new Exception($"One or two samples draw a mark in {theme.Name}.");
                if (Draw(Enumerable.Range(0, 30).Reverse().Select(At).ToArray()).SequenceEqual(empty))
                    throw new Exception($"Half a minute of samples draws no graph in {theme.Name}.");
            }
            Console.WriteLine("PASS graphs of zero, one and two samples show only their baseline");
        }
        finally { window.Close(); }
    }

    private static void FirstPromptChecks()
    {
        const System.Reflection.BindingFlags members = System.Reflection.BindingFlags.Instance |
            System.Reflection.BindingFlags.NonPublic;
        var window = new TerminalWindow(diagnostic: true) { Width = 900, Height = 420 };
        WorkspacePaneView? pane = null;
        try
        {
            window.Show();
            // Without the timer, only the output of the terminal can bring the folder.
            ((DispatcherTimer)typeof(TerminalWindow).GetField("folderTimer", members)!.GetValue(window)!).Stop();
            var session = new SessionInfo(Guid.NewGuid(), "pwsh", 1, 1, 1, true, false);
            pane = new WorkspacePaneView(new WorkspacePane(Guid.NewGuid(), session.Id), _ => { }, TerminalTheme.Carbon,
                window.InputScopes);
            window.Content = pane;
            Dispatcher.UIThread.RunJobs();
            var controller = pane.Controller;
            var state = (AttachmentState)typeof(SessionController).GetField("state", members)!.GetValue(controller)!;
            state.Reset(session);
            var folder = AppContext.BaseDirectory.TrimEnd('\\');
            var offset = 0L;
            void Output(string line)
            {
                state.Apply(new(session, new TerminalFrame(++offset, 400, 8, line.Length == 0 ? 0 : line.Length + 1, 0,
                    true, false, false, [new TerminalRun(0, 0, line, 0xCDD8E3, 0x15191F)], []),
                    Signals: TerminalSignals.None));
                ((Action?)typeof(SessionController).GetField("OutputChanged", members)!.GetValue(controller))!.Invoke();
                Dispatcher.UIThread.RunJobs();
            }
            string Shown() => pane.Footer.GetVisualDescendants().OfType<TextBlock>()
                .Select(text => text.Text ?? "").First(text => text == "Folder —" || text.Contains('\\'));
            void Settle(string expected, string label)
            {
                var until = DateTime.UtcNow.AddSeconds(10);
                while (Shown() != expected)
                {
                    if (DateTime.UtcNow > until) throw new Exception($"{label}: {Shown()}");
                    Dispatcher.UIThread.RunJobs();
                    Thread.Sleep(5);
                }
            }

            Output("");
            pane.Footer.Update(controller, default, sample: false);
            window.UpdateLayout();
            Settle("Folder —", "no prompt yet");
            Output("PS " + folder + ">");
            Settle(folder, "the first prompt shows its folder");
            Output("PS " + Path.GetDirectoryName(folder) + ">");
            for (var i = 0; i < 40; i++)
            {
                Thread.Sleep(5);
                Dispatcher.UIThread.RunJobs();
            }
            Settle(folder, "later prompts wait for the timer");
            if (Environment.GetEnvironmentVariable("AL_FEEDBACK_EVIDENCE") is { Length: > 0 } directory)
            {
                var now = System.Diagnostics.Stopwatch.GetTimestamp();
                foreach (var theme in new[] { TerminalTheme.Carbon, TerminalTheme.All.Single(item => item.Name == "Paper") })
                foreach (var seconds in new[] { 2, 30 })
                {
                    TerminalResourceSample[] history = [.. Enumerable.Range(0, seconds).Reverse().Select(age =>
                        new TerminalResourceSample(now - age * System.Diagnostics.Stopwatch.Frequency,
                            400 + age * 20, (ulong)(40 + age) << 20, 10000))];
                    pane.SetTheme(theme);
                    pane.Footer.ShowResourceGraphs = true;
                    pane.Footer.UpdateMetrics(history, now);
                    pane.Header.UpdateResources(ResourceHeaderMode.ValuesAndCharts, history, now);
                    Dispatcher.UIThread.RunJobs();
                    window.UpdateLayout();
                    using var image = new Avalonia.Media.Imaging.RenderTargetBitmap(
                        new PixelSize((int)window.ClientSize.Width, (int)window.ClientSize.Height));
                    image.Render(window);
                    image.Save(Path.Combine(Directory.CreateDirectory(directory).FullName,
                        $"new-pane-{theme.Name}-{seconds}-samples.png"));
                }
            }
            Console.WriteLine("PASS a new pane shows the folder of its first prompt without the timer");
        }
        finally
        {
            window.Content = null;
            pane?.DisposeAsync().AsTask().GetAwaiter().GetResult();
            window.Close();
        }
    }
}
