using Avalonia.Controls;

namespace AL.Desktop;

/// <summary>Withdraw just the assistant dialog that belongs to a revoked setting or review.</summary>
internal sealed class AssistantDialog(IDialogs host)
{
    private Window? active;
    internal int Revision { get; private set; }

    internal void Withdraw()
    {
        Revision++;
        if (active is { } window) host.Close(window);
    }

    internal async Task<bool> ShowAsync(Window window, Action opened)
    {
        if (host.IsOpen)
        {
            window.Close();
            return false;
        }
        active = window;
        var revision = Revision;
        try
        {
            return await host.ShowAsync<bool>(window, opened) && revision == Revision;
        }
        finally
        {
            if (active == window) active = null;
        }
    }
}
