using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace AL.Desktop;

/// <summary>What a tab does with the pointer: close, middle-click, double-click and drag along its row.</summary>
internal static class TabHabitChecks
{
    internal static void Run()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left };
        var closed = 0;
        var renamed = 0;
        var clicked = 0;
        List<(Guid Tab, int Index)> moved = [];
        var ids = new[] { Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid() };
        var tabs = ids.Select(_ => new Button { Width = 80, Height = 24, Content = "Tab" }).ToArray();
        var buttons = ids.Select(_ => new Button { Width = 22, Height = 24, Content = "x" }).ToArray();
        for (var index = 0; index < ids.Length; index++)
        {
            tabs[index].Click += (_, _) => clicked++;
            var tab = TabHabits.Attach(tabs[index], buttons[index], index == 0, () => Done(ref closed),
                () => Done(ref renamed), new ContextMenu());
            tab.Tag = ids[index];
            row.Children.Add(tab);
        }
        _ = new TabReorder(row, Brushes.Orange, (tab, place) => moved.Add((tab, place)));
        var window = new Window { Width = 400, Height = 100, Content = row };
        try
        {
            window.Show();
            Flush(window);
            Point Middle(Control control) =>
                control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
            void Click(Control control, MouseButton button = MouseButton.Left)
            {
                window.MouseMove(Middle(control));
                window.MouseDown(Middle(control), button);
                window.MouseUp(Middle(control), button);
                Flush(window);
            }
            void Drag(Control control, double by)
            {
                var from = Middle(control);
                window.MouseMove(from);
                window.MouseDown(from, MouseButton.Left);
                window.MouseMove(from + new Vector(by, 0), RawInputModifiers.LeftMouseButton);
                window.MouseUp(from + new Vector(by, 0), MouseButton.Left);
                Flush(window);
            }

            Check(buttons[0].Opacity == 1 && buttons[1].Opacity == 0, "only the active tab shows its close button");
            window.MouseMove(Middle(tabs[1]));
            Flush(window);
            Check(buttons[1].Opacity == 1, "the tab under the pointer shows its close button");

            Click(tabs[1], MouseButton.Middle);
            Check(closed == 1, "middle-click closes");

            Drag(tabs[1], 4);
            Check(moved.Count == 0 && clicked == 1, "a drag of less than 6 px is a click, received " + clicked + " clicks and " + renamed + " renames");
            Drag(tabs[0], 200);
            Check(moved.SequenceEqual([(ids[0], 1)]) && clicked == 1,
                "a drag moves the tab and is no click: " + string.Join(", ", moved));

            // The pause of the headless window is shorter than a double click, so another tab starts the count again.
            Click(tabs[1]);
            Click(tabs[2]);
            Click(tabs[2]);
            Dispatcher.UIThread.RunJobs();
            Check(renamed == 1, "double-click renames, received " + renamed);
        }
        finally { window.Close(); }
        Console.WriteLine("PASS tabs close by their button and the middle button, rename by two clicks and move by a drag");
    }

    private static Task Done(ref int count)
    {
        count++;
        return Task.CompletedTask;
    }

    private static void Flush(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        using var frame = window.CaptureRenderedFrame();
    }

    private static void Check(bool success, string label)
    {
        if (!success) throw new InvalidOperationException("Tab habits: " + label);
    }
}
