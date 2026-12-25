using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;

/// <summary>Runs the dispatcher until a view stands still, and draws it.</summary>
internal static class TourCapture
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(6);
    // Longer than the animations and the delayed work of a view that just opened.
    private static readonly TimeSpan Still = TimeSpan.FromMilliseconds(100);

    internal static void Pump(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }

    internal static void Until(Window window, Func<bool> done, string message) => Until(() =>
    {
        Pump(window);
        return done();
    }, message);

    internal static void Until(Func<bool> done, string message)
    {
        var watch = Stopwatch.StartNew();
        while (true)
        {
            Dispatcher.UIThread.RunJobs();
            if (done()) return;
            if (watch.Elapsed > Limit) throw new TimeoutException(message);
            Thread.Sleep(5);
        }
    }

    /// <summary>
    /// The picture of the window once it stopped changing: work that finishes later and timers get time to run, until
    /// nothing is loading and the drawings stay equal for a while.
    /// </summary>
    internal static byte[] Settle(Window window, Func<bool> loading, Action<Window> prepare)
    {
        var size = new PixelSize((int)window.ClientSize.Width, (int)window.ClientSize.Height);
        using var bitmap = new RenderTargetBitmap(size, new Vector(96, 96));
        var last = new byte[size.Width * size.Height * 4];
        var next = new byte[last.Length];
        var equal = 0;
        var watch = Stopwatch.StartNew();
        var changed = TimeSpan.Zero;
        while (watch.Elapsed < Limit)
        {
            Thread.Sleep(25);
            // Animations of a theme run on the clock of the renderer.
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Pump(window);
            StopMotion(window);
            prepare(window);
            Pump(window);
            bitmap.Render(window);
            Read(bitmap, next);
            equal = !loading() && next.AsSpan().SequenceEqual(last) ? equal + 1 : 0;
            (last, next) = (next, last);
            if (equal == 0) changed = watch.Elapsed;
            if (equal < 3 || watch.Elapsed - changed < Still) continue;
            using var stream = new MemoryStream();
            bitmap.Save(stream);
            return stream.ToArray();
        }
        throw new TimeoutException("The view did not stand still.");
    }

    // A blinking caret or a running transition would make two runs differ.
    private static void StopMotion(Window window)
    {
        foreach (var visual in window.GetVisualDescendants())
        {
            if (visual is Animatable { Transitions.Count: > 0 } moving) moving.Transitions = null;
            if (visual is TextBox box && box.CaretBrush != Brushes.Transparent) box.CaretBrush = Brushes.Transparent;
        }
    }

    private static void Read(Bitmap bitmap, byte[] pixels)
    {
        var pinned = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        try
        {
            bitmap.CopyPixels(new PixelRect(bitmap.PixelSize), pinned.AddrOfPinnedObject(), pixels.Length,
                bitmap.PixelSize.Width * 4);
        }
        finally { pinned.Free(); }
    }
}
