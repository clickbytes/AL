using AL.Desktop;
using AL.Session.Contracts;
using AL.Workspaces;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

internal static class DockChecks
{
    internal static void Run()
    {
        const RawInputModifiers chord = RawInputModifiers.Control | RawInputModifiers.Shift;
        var window = new TerminalWindow(true)
        {
            Width = 1080, Height = 670, CreateVoiceSource = () => new VoiceChecks.Speech()
        };
        try
        {
            window.Show();
            window.Activate();
            Flush();
            SubstituteSessionHost.WaitUntil(() => !window.BlocksTerminalInput, "initial host check");
            var primary = new SessionInfo(Guid.NewGuid(), "pwsh", 12000, 1, 1, true, false);
            var other = primary with { Id = Guid.NewGuid(), ProcessId = 12001 };
            var frame = new TerminalFrame(7, 90, 8, 0, 3, true, false, false,
                [new(0, 0, @"C:\work\App.cs(7,3): error CS0103", 0, 0)], []);
            ConnectedFixture.ShowScreen(window, primary);
            var split = ConnectedFixture.ShowSplit(window, primary, other, frame);
            split.Terminal.Show(frame);
            Flush();
            split.Terminal.Focus();
            Flush();
            var splitSize = split.Terminal.Bounds.Size;
            Press(Key.R, PhysicalKey.R, RawInputModifiers.Control | RawInputModifiers.Meta);
            var quick = window.GetVisualDescendants().OfType<QuickAskSurface>().Single();
            SubstituteSessionHost.WaitUntil(() => quick.IsKeyboardFocusWithin, "Ask AL over the active split");
            Check(split.Terminal.Bounds.Size == splitSize, "Ask AL keeps the split size");
            DismissAsk();
            Check(!quick.IsVisible && split.Terminal.IsFocused, "Escape returns to the original split");
            Press(Key.D, PhysicalKey.D, chord);
            var dock = window.GetVisualDescendants().OfType<WorkspaceToolDock>().Single();
            var destination = window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "WorkspaceInputTarget");
            Check(dock.IsEffectivelyVisible && Button("DockDetails").IsFocused, "keyboard entry");
            Check(destination.Text?.Contains("Right dock · Details") == true, "dock input target");
            Press(Key.Right, PhysicalKey.ArrowRight);
            Press(Key.Right, PhysicalKey.ArrowRight);
            var problems = dock.GetVisualDescendants().OfType<ListBox>().Single(b => b.Name == "DockProblemList");
            SubstituteSessionHost.WaitUntil(() => problems.IsEffectivelyVisible && problems.ItemCount == 1,
                "The dock did not show a diagnostic for the active pane.");
            Click("DockProblemsPin");
            Press(Key.Escape, PhysicalKey.Escape);
            Check(split.Terminal.IsFocused && dock.IsEffectivelyVisible, "Escape to original terminal");
            Check(destination.Text?.Contains("Right dock") != true, "clear dock input target");
            VisualConsistencyChecks.Capture(window, TerminalTheme.Carbon, 1, "dock-problems");
            Press(Key.Left, PhysicalKey.ArrowLeft, RawInputModifiers.Alt);
            Check(window.Terminal.IsFocused && problems.ItemCount == 1, "the terminal keeps focus beside the dock");
            Click("DockWatch");
            Click("DockProblems");
            Check(problems.ItemCount == 1, "the pinned view follows the original source");
            Click("DockProblemsPin");
            SubstituteSessionHost.WaitUntil(() => problems.ItemCount == 0, "Follow did not return to the active terminal.");
            Click("DockAssistant");
            Check(dock.Current == DockToolIds.Assistant && window.CaptureMainWindow()?.Dock?.Width == 380,
                "first AL open uses a wider dock");
            Click("DockSplit");
            Check(dock.Shows(DockToolIds.Assistant) && problems.IsEffectivelyVisible &&
                Button("DockAssistant").IsFocused, "AL above Problems");
            var question = dock.GetVisualDescendants().OfType<TextBox>().Single(b => b.Name == "AssistantQuestion");
            var sizeBeforeAsk = split.Terminal.Bounds.Size;
            Press(Key.R, PhysicalKey.R, RawInputModifiers.Control | RawInputModifiers.Meta);
            SubstituteSessionHost.WaitUntil(() => quick.IsKeyboardFocusWithin, "shortcut pops out over a visible AL dock");
            Check(dock.IsEffectivelyVisible && quick.IsVisualAncestorOf(question) &&
                split.Terminal.Bounds.Size == sizeBeforeAsk, "borrow the same editor without collapsing the split");
            DismissAsk();
            Check(dock.IsVisualAncestorOf(question), "restore the borrowed editor");
            SubstituteSessionHost.Wait(window.OpenAssistantDockAsync());
            var viewport = dock.GetVisualDescendants().OfType<ScrollViewer>().Single(b => b.Name == "DockAssistantViewport");
            var sources = dock.GetVisualDescendants().OfType<ListBox>().Single(b => b.Name == "AssistantSources");
            SubstituteSessionHost.WaitUntil(() => question.IsFocused && question.TranslatePoint(default, viewport) is { } origin &&
                origin.Y >= 0 && origin.Y + question.Bounds.Height <= viewport.Bounds.Height,
                "Open in dock should reveal the question inside a short split");
            Check(!sources.IsEffectivelyVisible && Button("AssistantSetup").IsEffectivelyVisible,
                "Global has no project evidence in the dock");
            Click("AssistantActivity");
            Check(sources.IsEffectivelyVisible && sources.Bounds.Height > 0 && sources.Bounds.Height < 480,
                "bounded AL sources list in a short split");
            Click("AssistantAsk");
            Check(!sources.IsEffectivelyVisible && question.IsEffectivelyVisible, "back to the Global editor");
            void DismissAsk()
            {
                var editor = quick.GetVisualDescendants().OfType<TextBox>().Single(b => b.Name == "AssistantQuestion");
                if (editor.IsReadOnly)
                {
                    Press(Key.Escape, PhysicalKey.Escape);
                    SubstituteSessionHost.WaitUntil(() => !editor.IsReadOnly, "cancel hands-free voice");
                }
                Press(Key.Escape, PhysicalKey.Escape);
            }
            dock.FocusTab();
            Press(Key.Down, PhysicalKey.ArrowDown);
            Check(Button("DockProblems").IsFocused && dock.Current == DockToolIds.Problems, "lower group entry");
            var divider = dock.GetVisualDescendants().OfType<Border>().Single(c => c.Name == "DockDivider");
            Drag(divider, new Point(50, 3), new Vector(0, 40));
            var divided = window.CaptureMainWindow()?.Dock;
            Check(divided is { LowerActive: true, Lower.Selected: DockToolIds.Problems, SplitPercent: > 50,
                Upper.Selected: DockToolIds.Assistant }, "group ratio and active selections");
            Menu("DockProblems", "Move to upper group");
            Check(window.CaptureMainWindow()?.Dock?.Upper.Tabs is [DockToolIds.Assistant, DockToolIds.Problems],
                "move tab between groups");
            Menu("DockProblems", "Move left");
            Check(window.CaptureMainWindow()?.Dock?.Upper.Tabs is [DockToolIds.Problems, DockToolIds.Assistant],
                "reorder within group");
            var firstTab = Button("DockProblems");
            var nextTab = Button("DockAssistant");
            Drag(firstTab, new Point(10, 10), new Vector(nextTab.Bounds.Right - firstTab.Bounds.Left - 15, 0));
            Check(window.CaptureMainWindow()?.Dock?.Upper.Tabs is [DockToolIds.Assistant, DockToolIds.Problems],
                "drag tab to the right");
            var problemTab = Button("DockProblems");
            var targetTab = Button("DockFiles");
            var origin = new Point(10, 10);
            var target = targetTab.TranslatePoint(origin, problemTab)!.Value;
            Drag(problemTab, origin, new Vector(target.X - origin.X, target.Y - origin.Y));
            Check(window.CaptureMainWindow()?.Dock is { LowerActive: true, Lower.Selected: DockToolIds.Problems,
                Upper.Tabs: [DockToolIds.Assistant] }, "drag a tool across groups");
            Click("DockJoin");
            Check(!divider.IsEffectivelyVisible && window.CaptureMainWindow()?.Dock?.Lower is null, "merge groups");
            dock.Restore(divided!);
            Flush();
            Check(divider.IsEffectivelyVisible && dock.Current == DockToolIds.Problems &&
                dock.Shows(DockToolIds.Assistant), "restore both groups");
            Click("DockPin");
            var rail = Button("DockRailAssistant");
            Check(rail.IsEffectivelyVisible && !dock.IsEffectivelyVisible && window.Terminal.IsFocused &&
                window.CaptureMainWindow()?.Dock is { Pinned: false, Visible: true }, "auto-hide rail");
            var terminalWidth = window.Terminal.Bounds.Width;
            Click("DockRailAssistant");
            Check(dock.IsEffectivelyVisible && Button("DockAssistant").IsFocused && window.Terminal.Bounds.Width == terminalWidth,
                "rail preview does not resize terminal");
            Press(Key.Escape, PhysicalKey.Escape);
            Check(rail.IsEffectivelyVisible && !dock.IsEffectivelyVisible && window.Terminal.IsFocused,
                "Escape folds the dock back to the rail");
            Press(Key.D, PhysicalKey.D, chord);
            Check(Button("DockAssistant").IsFocused, "Ctrl+Shift+D opens the hidden group");
            window.Terminal.Focus();
            Flush();
            Check(!dock.IsEffectivelyVisible && rail.IsEffectivelyVisible, "focus leaving the dock collapses the overlay");
            Press(Key.D, PhysicalKey.D, chord);
            Click("DockPin");
            Check(!rail.IsEffectivelyVisible && dock.IsEffectivelyVisible && window.CaptureMainWindow()?.Dock?.Pinned == true,
                "pin groups");
            Click("DockSessions");
            Check(dock.Current == DockToolIds.Sessions, "sessions page");
            var resize = dock.GetVisualDescendants().OfType<Border>().Single(c => c.Name == "DockResize");
            var before = dock.Bounds.Width;
            Drag(resize, new Point(3, 80), new Vector(-50, 0));
            var saved = window.CaptureMainWindow()?.Dock;
            Check(saved is { Visible: true, View: DockToolIds.Sessions } && Math.Abs(saved.Width - before - 50) < 3,
                $"resized layout from {before} to {saved?.Width}");
            window.Width = 680;
            Flush();
            Check(!divider.IsEffectivelyVisible && dock.Shows(DockToolIds.Sessions) &&
                !dock.Shows(DockToolIds.Assistant) && window.CaptureMainWindow()?.Dock?.Lower is not null,
                "narrow mode shows one page without erasing the split");
            Press(Key.D, PhysicalKey.D, chord);
            if (!dock.IsKeyboardFocusWithin) Press(Key.D, PhysicalKey.D, chord);
            Press(Key.Escape, PhysicalKey.Escape);
            Check(!dock.IsEffectivelyVisible && window.Terminal.IsFocused, "close narrow overlay");
            Press(Key.I, PhysicalKey.I, chord);
            Check(dock.IsEffectivelyVisible && dock.Current == DockToolIds.Sessions, "restore last page");
            window.Width = 1080;
            Flush();
            Check(divider.IsEffectivelyVisible && dock.Shows(DockToolIds.Assistant) &&
                dock.Shows(DockToolIds.Sessions), "widening restores both groups");
            Click("DockClose");
            Check(!dock.IsEffectivelyVisible && window.Terminal.IsFocused, "dismiss button");
            Console.WriteLine("PASS right dock groups, drag, menu, auto-hide, keyboard, follow, saved layout and narrow Escape");
        }
        finally { window.Close(); }

        void Flush() => VisualConsistencyChecks.Flush(window);
        Button Button(string name) => window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == name);
        void Menu(string name, string action)
        {
            var item = Button(name).ContextMenu!.Items.OfType<MenuItem>().Single(i => Equals(i.Header, action));
            Check(item.IsEnabled, action);
            item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Flush();
        }
        void Drag(Control control, Point from, Vector delta)
        {
            var start = control.TranslatePoint(from, window)!.Value;
            window.MouseMove(start);
            Flush();
            window.MouseDown(start, MouseButton.Left);
            window.MouseMove(start + delta, RawInputModifiers.LeftMouseButton);
            Flush();
            window.MouseUp(start + delta, MouseButton.Left);
            Flush();
        }
        void Click(string name)
        {
            Button(name).RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
            Flush();
        }
        void Press(Key key, PhysicalKey physical, RawInputModifiers modifiers = RawInputModifiers.None)
        {
            window.KeyPress(key, modifiers, physical, "");
            window.KeyRelease(key, modifiers, physical, "");
            Flush();
        }
    }

    private static void Check(bool success, string stage)
    {
        if (!success) throw new InvalidOperationException("Right dock check failed at " + stage);
    }
}
