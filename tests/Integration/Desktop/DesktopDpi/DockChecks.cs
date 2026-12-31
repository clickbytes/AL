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
        var window = new TerminalWindow(true) { Width = 1080, Height = 670 };
        try
        {
            window.Show();
            window.Activate();
            var primary = new SessionInfo(Guid.NewGuid(), "pwsh", 12000, 1, 1, true, false);
            var other = primary with { Id = Guid.NewGuid(), ProcessId = 12001 };
            var frame = new TerminalFrame(7, 90, 8, 0, 3, true, false, false,
                [new(0, 0, @"C:\work\App.cs(7,3): error CS0103", 0, 0)], []);
            ConnectedFixture.SetCurrent(window.Controller, primary);
            window.RefreshInventory([primary], primary, connected: true);
            var split = ConnectedFixture.ShowSplit(window, primary, other, frame);
            split.Terminal.Show(frame);
            Flush();
            split.Terminal.Focus();
            Flush();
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
            Click("DockSessions");
            Check(dock.Current == WorkspaceDockView.Sessions, "sessions page");
            var resize = dock.GetVisualDescendants().OfType<Border>().Single(c => c.Name == "DockResize");
            var start = resize.TranslatePoint(new Point(3, 80), window)!.Value;
            window.MouseDown(start, MouseButton.Left);
            window.MouseMove(start - new Vector(50, 0));
            window.MouseUp(start - new Vector(50, 0), MouseButton.Left);
            Flush();
            var saved = window.CaptureMainWindow()?.Dock;
            Check(saved is { Visible: true, View: WorkspaceDockView.Sessions, Width: > 330 }, "resized layout");
            window.Width = 680;
            Flush();
            Press(Key.D, PhysicalKey.D, chord);
            if (!dock.IsKeyboardFocusWithin) Press(Key.D, PhysicalKey.D, chord);
            Press(Key.Escape, PhysicalKey.Escape);
            Check(!dock.IsEffectivelyVisible && window.Terminal.IsFocused, "close narrow overlay");
            Press(Key.I, PhysicalKey.I, chord);
            Check(dock.IsEffectivelyVisible && dock.Current == WorkspaceDockView.Sessions, "restore last page");
            Click("DockClose");
            Check(!dock.IsEffectivelyVisible && window.Terminal.IsFocused, "dismiss button");
            Console.WriteLine("PASS right dock keyboard, pinned problems, follow, bounded width, saved page and narrow Escape");
        }
        finally { window.Close(); }

        void Flush() => VisualConsistencyChecks.Flush(window);
        Button Button(string name) => window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == name);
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
