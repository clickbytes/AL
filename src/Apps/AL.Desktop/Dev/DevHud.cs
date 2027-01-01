using Avalonia.Controls;

namespace AL.Desktop;

internal sealed class DevHud(Window window) : IDisposable
{
    private ChaosHud? overlay;

    internal bool Shown => overlay is not null;

    internal Task ToggleAsync()
    {
        if (Shown) Dispose();
        else
        {
            var host = AlDialogHost.For(window);
            overlay = new();
            host.Children.Insert(Math.Min(1, host.Children.Count), overlay);
            overlay.Start(window);
        }
        return Task.CompletedTask;
    }

    public void Dispose()
    {
        if (overlay is null) return;
        overlay.Stop();
        if (overlay.Parent is Panel host) host.Children.Remove(overlay);
        overlay = null;
    }
}
