using System.Diagnostics;
using Avalonia.Threading;

/// <summary>Runs the loop of the dispatcher, and with it its timers, for a view that answers after a while.</summary>
internal static class DispatcherPump
{
    internal static void Until(Func<bool> done, string what)
    {
        var waited = Stopwatch.StartNew();
        while (!done())
        {
            if (waited.Elapsed > CheckLimits.Hang) throw new TimeoutException(what);
            using var slice = new CancellationTokenSource(10);
            Dispatcher.UIThread.MainLoop(slice.Token);
        }
    }
}
