using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using System.Reflection;

namespace AL.Desktop;

internal static class QolTextSizeChecks
{
    internal static void Run()
    {
        CheckPaneOverrideAndReset();
        CheckDisposedPaneIgnoresActions();
        Console.WriteLine("PASS terminal text size pane actions");
    }

    private static void CheckPaneOverrideAndReset()
    {
        var pane = new WorkspacePane(Guid.NewGuid(), null);
        var view = new Pane(pane, _ => { }, TerminalTheme.All[0], null, ConnectedFixture.Agents);
        const int inheritedSize = 14;
        view.SetFontSize(inheritedSize, isOverride: false);
        if (view.FontSizeOverride is not null)
            throw new InvalidOperationException("An inherited pane font size was marked as an override.");

        view.ApplyTextSizeAction(TerminalTextSizeAction.Increase, inheritedSize);
        if (view.Terminal.TerminalFontSize != inheritedSize + 1 || view.FontSizeOverride != inheritedSize + 1)
            throw new InvalidOperationException("Increasing pane text size did not create the expected local override.");

        view.SetFontSize(20, isOverride: false);
        if (view.Terminal.TerminalFontSize != inheritedSize + 1)
            throw new InvalidOperationException("An inherited settings update replaced a pane's local text size override.");

        view.ApplyTextSizeAction(TerminalTextSizeAction.Reset, inheritedSize);
        if (view.Terminal.TerminalFontSize != inheritedSize || view.FontSizeOverride is not null)
            throw new InvalidOperationException("Reset did not restore the inherited pane text size.");

        view.SetFontSize(6, isOverride: false);
        view.ApplyTextSizeAction(TerminalTextSizeAction.Decrease, inheritedSize);
        if (view.Terminal.TerminalFontSize != 6 || view.FontSizeOverride != 6)
            throw new InvalidOperationException("Pane text size decrease did not clamp at the supported minimum.");

        view.SetFontSize(72, isOverride: true);
        view.ApplyTextSizeAction(TerminalTextSizeAction.Increase, inheritedSize);
        if (view.Terminal.TerminalFontSize != 72 || view.FontSizeOverride != 72)
            throw new InvalidOperationException("Pane text size increase did not clamp at the supported maximum.");
    }

    private static void CheckDisposedPaneIgnoresActions()
    {
        var view = new Pane(new WorkspacePane(Guid.NewGuid(), null), _ => { }, TerminalTheme.All[0], null,
            ConnectedFixture.Agents);
        var before = view.Terminal.TerminalFontSize;
        view.DisposeAsync().AsTask().GetAwaiter().GetResult();
        view.ApplyTextSizeAction(TerminalTextSizeAction.Increase, 14);
        if (view.Terminal.TerminalFontSize != before || view.FontSizeOverride is not null)
            throw new InvalidOperationException("A detached pane accepted a text size action after disposal.");
    }

    internal static void CheckRouted(TerminalWindow window, WorkspacePane left, WorkspacePane right,
        Pane first, Pane second)
    {
        const BindingFlags members = BindingFlags.Instance | BindingFlags.NonPublic;
        typeof(TerminalWindow).GetMethod("ConfigurePaneMenu", members)!
            .Invoke(window, [left, first]);
        typeof(TerminalWindow).GetMethod("ConfigurePaneMenu", members)!
            .Invoke(window, [right, second]);
        var firstSize = first.Terminal.TerminalFontSize;
        var secondSize = second.Terminal.TerminalFontSize;
        var shellInput = new List<string>();
        first.Terminal.Input += value => { shellInput.Add(value); return Task.CompletedTask; };
        second.Terminal.Input += value => { shellInput.Add(value); return Task.CompletedTask; };
        first.Terminal.Focus();
        window.KeyPress(Key.OemPlus, RawInputModifiers.Control, PhysicalKey.Equal, "");
        window.KeyRelease(Key.OemPlus, RawInputModifiers.Control, PhysicalKey.Equal, "");
        Dispatcher.UIThread.RunJobs();
        if (first.Terminal.TerminalFontSize != firstSize + 1 || second.Terminal.TerminalFontSize != secondSize ||
            !first.Terminal.IsFocused || shellInput.Count != 0)
            throw new InvalidOperationException("Ctrl+Plus did not resize only the focused pane while preserving focus.");
        var firstStatus = first.Footer.GetVisualDescendants().OfType<TextBlock>().Single(item => item.Name == "PaneStatus");
        if (firstStatus.Text != $"Text size · {firstSize + 1}")
            throw new InvalidOperationException("Keyboard text size feedback was not shown in the focused pane footer.");

        window.KeyPress(Key.D0, RawInputModifiers.Control, PhysicalKey.Digit0, "");
        window.KeyRelease(Key.D0, RawInputModifiers.Control, PhysicalKey.Digit0, "");
        Dispatcher.UIThread.RunJobs();
        if (first.Terminal.TerminalFontSize != firstSize || first.FontSizeOverride is not null ||
            firstStatus.Text != $"Text size · {firstSize} · Default")
            throw new InvalidOperationException("Ctrl+0 did not restore inherited size and show default feedback.");

        var beforeWheelFirst = first.Terminal.TerminalFontSize;
        var beforeWheelSecond = second.Terminal.TerminalFontSize;
        window.MouseWheel(second.Terminal.TranslatePoint(new Point(8, 8), window)!.Value,
            new Vector(0, 1), RawInputModifiers.Control);
        Dispatcher.UIThread.RunJobs();
        if (first.Terminal.TerminalFontSize != beforeWheelFirst || second.Terminal.TerminalFontSize != beforeWheelSecond + 1 ||
            !first.Terminal.IsFocused)
            throw new InvalidOperationException("Ctrl+wheel did not resize the pointer target independently of keyboard focus.");
        var secondStatus = second.Footer.GetVisualDescendants().OfType<TextBlock>().Single(item => item.Name == "PaneStatus");
        if (secondStatus.Text != $"Text size · {beforeWheelSecond + 1}")
            throw new InvalidOperationException("Wheel text size feedback was not shown in the pointer target footer.");

        var saved = window.CaptureMainWindow() ?? throw new InvalidOperationException("Expected a workspace snapshot.");
        var snapshotPanes = saved.Tabs.SelectMany(tab => tab.Root.EnumeratePanes())
            .ToDictionary(pane => pane.Id);
        if (snapshotPanes[left.PaneId].FontSizeDip is not null || snapshotPanes[right.PaneId].FontSizeDip != beforeWheelSecond + 1)
            throw new InvalidOperationException("Saving a split lost the distinction between an inherited and an explicit text size.");

        var secondSizeAfterWheel = second.Terminal.TerminalFontSize;
        second.Terminal.CtrlWheelZoomEnabled = false;
        window.MouseWheel(second.Terminal.TranslatePoint(new Point(8, 8), window)!.Value,
            new Vector(0, 1), RawInputModifiers.Control);
        if (second.Terminal.TerminalFontSize != secondSizeAfterWheel)
            throw new InvalidOperationException("Disabled Ctrl+wheel still changed terminal text size.");
        var binding = ShortcutSelection.From(DesktopPreferences.Default).With("terminal.text-size:increase", null);
        first.Terminal.SetInputPreferences(new(binding, true, false, false, default));
        window.KeyPress(Key.Add, RawInputModifiers.Control, PhysicalKey.NumPadAdd, "");
        window.KeyRelease(Key.Add, RawInputModifiers.Control, PhysicalKey.NumPadAdd, "");
        if (first.Terminal.TerminalFontSize != firstSize)
            throw new InvalidOperationException("Removing the increase shortcut left the numpad alias active.");
    }
}
