using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed class VoiceMeter : Control
{
    private readonly IBrush ink;
    private readonly int[] history = new int[11];

    internal VoiceMeter(IBrush ink)
    {
        this.ink = ink;
        Name = "VoiceMeter";
        Width = 43;
        Height = 18;
        AutomationProperties.SetName(this, "Microphone level");
    }

    internal int Level => history[^1];

    internal void Reset()
    {
        Array.Clear(history);
        InvalidateVisual();
    }

    internal void Push(int percent)
    {
        Array.Copy(history, 1, history, 0, history.Length - 1);
        history[^1] = percent;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        for (int i = 0; i < history.Length; i++)
        {
            var height = Math.Max(2, Math.Round(Bounds.Height * history[i] / 100));
            context.FillRectangle(ink, new Rect(i * 4, (Bounds.Height - height) / 2, 3, height));
        }
    }
}
