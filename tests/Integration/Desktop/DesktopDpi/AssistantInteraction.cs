using AL.Desktop;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using static SubstituteSessionHost;

internal static class AssistantInteraction
{
    internal static Point PointAt(Window window, Button button)
    {
        Point point = default;
        WaitUntil(() =>
        {
            VisualConsistencyChecks.Flush(window);
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            point = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window)!.Value;
            return window.InputHitTest(point) is Visual hit && (hit == button || button.IsVisualAncestorOf(hit));
        }, "pointer reaches " + button.Name);
        window.MouseMove(point);
        return point;
    }

    internal static void WaitForPopup(Window window, QuickAskSurface quick)
    {
        WaitUntil(() =>
        {
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            return quick.RenderTransform is null;
        }, "popup settles after sliding");
        VisualConsistencyChecks.Flush(window);
    }

    internal static void Check(bool success, string stage)
    {
        if (!success) throw new InvalidOperationException("Assistant: " + stage);
    }
}
