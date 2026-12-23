using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed class TabCpuIndicator : Grid
{
    private readonly Border fill = new()
    {
        Height = 2, IsVisible = false, IsHitTestVisible = false,
        HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Bottom
    };
    private readonly Button button;
    private static readonly IBrush Low = Brush.Parse("#39A779");
    private static readonly IBrush Medium = Brush.Parse("#C4A039");
    private static readonly IBrush High = Brush.Parse("#D47C43");
    private static readonly IBrush Critical = Brush.Parse("#D65462");
    private TabCpuReading? reading;
    private IBrush low = Low, medium = Medium, high = High, critical = Critical;

    internal TabCpuIndicator(Control content, Button button)
    {
        this.button = button;
        Children.Add(content);
        Children.Add(fill);
        SizeChanged += (_, _) => UpdateBar();
    }

    internal string Caption { get; set; } = "";

    internal void Describe(string caption)
    {
        Caption = caption;
        Update(reading);
    }

    internal void ApplyAppearance(ResolvedAppearance appearance)
    {
        ArgumentNullException.ThrowIfNull(appearance);
        var roles = appearance.Roles;
        low = Brush.Parse(roles.TabCpuLow);
        medium = Brush.Parse(roles.TabCpuMedium);
        high = Brush.Parse(roles.TabCpuHigh);
        critical = Brush.Parse(roles.TabCpuCritical);
        UpdateBar();
    }

    internal void Update(TabCpuReading? next)
    {
        reading = next;
        UpdateBar();
        var hint = next is { } current
            ? $"{Caption} · CPU {current.Usage / current.Limit:P0} of sampled terminal limits"
            : Caption;
        AutomationProperties.SetName(button, hint);
        ToolTip.SetTip(button, hint);
    }

    private void UpdateBar()
    {
        var fraction = reading?.Fraction ?? 0;
        fill.IsVisible = fraction >= .1 && Bounds.Width > 0;
        fill.Width = fraction * Bounds.Width;
        fill.Background = fraction switch { >= .90 => critical, >= .75 => high, >= .50 => medium, _ => low };
    }
}
