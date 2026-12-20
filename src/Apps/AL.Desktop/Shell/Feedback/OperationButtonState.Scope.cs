using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;

namespace AL.Desktop;

internal static partial class OperationButtonState
{
    // The content presenter rounds both horizontal edges at fractional display scales.
    private const double ContentRoundingAllowance = 2;

    internal static IDisposable Begin(Button button, string pending) => new PendingLabel(button, pending);

    internal static void ReserveWidth(Button button, string pending)
    {
        var text = new TextBlock
        {
            FontFamily = button.FontFamily, FontSize = button.FontSize, FontStretch = button.FontStretch,
            FontStyle = button.FontStyle, FontWeight = button.FontWeight
        };
        var available = new Size(double.PositiveInfinity, double.PositiveInfinity);
        double Measure(string label)
        {
            text.Text = label;
            text.Measure(available);
            return text.DesiredSize.Width;
        }
        var labelWidth = Math.Max(Measure(pending), Measure(button.Content as string ?? ""));
        var inset = button.Padding.Left + button.Padding.Right + button.BorderThickness.Left + button.BorderThickness.Right;
        button.MinWidth = Math.Max(button.MinWidth, Math.Ceiling(labelWidth + inset + ContentRoundingAllowance));
    }

    private sealed class PendingLabel : IDisposable
    {
        private readonly Button button;
        private readonly object? content;
        private readonly string? name;
        private readonly double width;

        internal PendingLabel(Button button, string pending)
        {
            this.button = button;
            content = button.Content;
            name = AutomationProperties.GetName(button);
            width = button.Width;
            if (button.Bounds.Width > 0) button.Width = button.Bounds.Width;
            button.Content = new TextBlock { Text = pending, TextTrimming = TextTrimming.CharacterEllipsis };
            AutomationProperties.SetName(button, pending);
        }

        public void Dispose()
        {
            button.Width = width;
            button.Content = content;
            AutomationProperties.SetName(button, name);
        }
    }
}
