using System.Diagnostics;
using System.Globalization;
using AL.Session.Contracts;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace AL.Desktop;

/// <summary>
/// The cost of drawing one frame of a full 200 by 50 terminal with colours, links and a selection. It is a
/// measurement and not a check: run it with --frames, at Normal priority.
/// </summary>
internal static class TerminalFrameMeasurement
{
    private const int Columns = 200;
    private const int Rows = 50;
    private const int WarmUp = 200;
    private const int Frames = 2000;

    internal static void Run()
    {
        var view = new TerminalView();
        var drawn = 0;
        view.Drawn += _ => drawn++;
        var size = new PixelSize((int)(2 * TerminalGrid.Inset + Columns * TerminalGrid.CellWidth),
            (int)(2 * TerminalGrid.Inset + Rows * TerminalGrid.CellHeight));
        var window = new Window { Width = size.Width, Height = size.Height, Content = view };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            Require(view.GridSize == (Columns, Rows), $"The view holds {view.GridSize} cells.");
            view.Show(Screen());
            Console.WriteLine($"Frame measurement: {Columns}x{Rows}, {Frames} frames after {WarmUp} to warm up, " +
                $"priority {Process.GetCurrentProcess().PriorityClass}.");
            using var bitmap = new RenderTargetBitmap(size);

            // Without a selection the plain runs are drawn as whole blocks of glyphs.
            Hover(window, view);
            Measure("colours and a link", view, bitmap, ref drawn);

            window.MouseDown(At(20, 3), MouseButton.Left);
            window.MouseMove(At(180, 46));
            window.MouseUp(At(180, 46), MouseButton.Left);
            Hover(window, view);
            Require(view.HasSelection, "Nothing was selected.");
            Measure("colours, a link and a selection", view, bitmap, ref drawn);
        }
        finally { window.Close(); }
    }

    private static void Measure(string scenario, TerminalView view, RenderTargetBitmap bitmap, ref int drawn)
    {
        for (var frame = 0; frame < WarmUp; frame++) bitmap.Render(view);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        var times = new double[Frames];
        var before = drawn;
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        for (var frame = 0; frame < Frames; frame++)
        {
            var started = Stopwatch.GetTimestamp();
            bitmap.Render(view);
            times[frame] = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        }
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        Require(drawn - before == Frames, "Not every frame was drawn.");
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"{scenario}: median {BenchStats.Percentile(times, 50):0.000} ms, " +
            $"p95 {BenchStats.Percentile(times, 95):0.000} ms, " +
            $"{allocated / Frames} bytes allocated per frame"));
    }

    private static void Hover(Window window, TerminalView view)
    {
        window.MouseMove(At(15, 1), RawInputModifiers.Control);
        Require(view.HoveredTarget is not null, "No link is under the pointer.");
    }

    private static Point At(int column, int row) => new(TerminalGrid.Inset + TerminalGrid.CellWidth * (column + .5),
        TerminalGrid.Inset + TerminalGrid.CellHeight * (row + .5));

    // Every cell of every row is filled: bold, a web address, underline, inverse, italic and text that is not ASCII.
    private static TerminalFrame Screen()
    {
        var runs = new List<TerminalRun>();
        for (var row = 0; row < Rows; row++)
        {
            var number = row.ToString("00", CultureInfo.InvariantCulture);
            Add(0, $"row {number}".PadRight(10), 0xFFD479, 0x15191F, 1);
            Add(10, $"https://example.com/docs/row/{number}".PadRight(40), 0x79C0FF, 0x15191F, 0);
            Add(50, $"{number} passed, 0 failed, output follows".PadRight(50, '.'), 0x7EE787, 0x15191F, 4);
            Add(100, $"{number} inverse block of text".PadRight(40), 0xCDD8E3, 0x212B30, 8);
            Add(140, $"{number} slanted words here".PadRight(40), 0xFF7B72, 0x15191F, 2);
            Add(180, "┌──┐ zażółć │ └──┘ ∑", 0xD2A8FF, 0x1E2630, 0);

            void Add(int column, string text, int foreground, int background, int style) =>
                runs.Add(new TerminalRun(row, column, text, foreground, background, style));
        }
        return new TerminalFrame(1, Columns, Rows, 0, Rows - 1, true, false, false, [.. runs], []);
    }

    private static void Require(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }
}
