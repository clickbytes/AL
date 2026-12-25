using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Threading;

namespace AL.Desktop;

/// <summary>
/// What every tab of a row does: a close button while the tab is active, under the pointer or has the keyboard focus,
/// middle-click to close, double-click to rename and its menu.
/// </summary>
internal static class TabHabits
{
    // Whether the last press on any tab row was a left press on a tab. The count of clicks does not tell the buttons
    // apart, and a click can replace the row, so no one row can know.
    private static bool tabPressed;

    /// <returns>The tab and its close button side by side.</returns>
    internal static StackPanel Attach(Button tab, Button close, bool active, Func<Task> closeTab, Func<Task> rename,
        ContextMenu menu)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Children = { tab, close } };
        var pointed = false;
        // The button keeps its place while unseen, so that no tab moves under the pointer.
        void Show()
        {
            var shown = active || pointed || row.IsKeyboardFocusWithin;
            close.Opacity = shown ? 1 : 0;
            close.IsHitTestVisible = shown;
        }
        row.PointerEntered += (_, _) =>
        {
            pointed = true;
            Show();
        };
        row.PointerExited += (_, _) =>
        {
            pointed = false;
            Show();
        };
        row.PropertyChanged += (_, change) =>
        {
            if (change.Property == InputElement.IsKeyboardFocusWithinProperty) Show();
        };
        close.Click += async (_, _) => await closeTab();
        row.AddHandler(InputElement.PointerReleasedEvent, async (_, e) =>
        {
            // A release outside the tab takes the click back.
            if (e.InitialPressMouseButton != MouseButton.Middle ||
                !new Rect(row.Bounds.Size).Contains(e.GetPosition(row))) return;
            e.Handled = true;
            await closeTab();
        }, RoutingStrategies.Bubble, handledEventsToo: true);
        // The count of clicks, because the first click can replace the tab with a new one. The second press is not a
        // click, which would take the focus from the dialog that renames. The row hears a press before its tab.
        var followsTab = false;
        row.AddHandler(InputElement.PointerPressedEvent, (_, _) =>
        {
            followsTab = tabPressed;
            tabPressed = false;
        }, RoutingStrategies.Tunnel);
        tab.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
        {
            tabPressed = e.GetCurrentPoint(tab).Properties.IsLeftButtonPressed;
            if (e.ClickCount != 2 || !tabPressed || !followsTab) return;
            e.Handled = true;
            Dispatcher.UIThread.Post(async () => await rename());
        }, RoutingStrategies.Tunnel);
        tab.ContextMenu = menu;
        Show();
        return row;
    }
}
