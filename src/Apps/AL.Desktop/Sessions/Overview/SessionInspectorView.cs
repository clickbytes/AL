using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed class SessionInspectorView : Border
{
    private readonly ResourceDisplay display;

    internal event Action? Reload;
    internal event Action<ResourceTarget, int>? ApplyLimit;
    internal event Action? OpenResources;

    internal SessionInspectorView(IBrush surface, IBrush text, IBrush muted, IBrush accent, IBrush border, IBrush selected)
    {
        Background = surface;
        BorderBrush = border;
        BorderThickness = new Thickness(1, 0, 0, 0);
        var resources = ResourceDisplay.ActionButton("InspectorOpenResources", "Resources", text, border);
        resources.Click += (_, _) => OpenResources?.Invoke();
        display = new ResourceDisplay("Inspector", text, muted, accent, border, resources);
        display.Reload += () => Reload?.Invoke();
        display.ApplyLimit += (target, value) => ApplyLimit?.Invoke(target, value);
        Child = new ScrollViewer { Content = display };
    }

    internal void Update(ResourceViewState state) => display.Update(state);
}
