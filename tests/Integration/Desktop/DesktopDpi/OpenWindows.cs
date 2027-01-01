using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;

/// <summary>The windows that are open, so that those a failed check left behind do not meet the next check.</summary>
internal sealed class OpenWindows
{
    private readonly List<Window> open = [];

    internal OpenWindows()
    {
        Window.WindowOpenedEvent.AddClassHandler<Window>((window, _) => open.Add(window));
        Window.WindowClosedEvent.AddClassHandler<Window>((window, _) => open.Remove(window));
    }

    internal void CloseAllBut(Window? kept)
    {
        foreach (var window in open.Where(window => window != kept).ToArray()) window.Close();
        Dispatcher.UIThread.RunJobs();
    }
}
