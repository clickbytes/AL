using System.Diagnostics;
using System.Globalization;
using AL.Session.Contracts;
using SkiaSharp;

namespace AL.Desktop;

internal sealed record PaintSample(int Index, long SubmitTick, long WriteCompletedTick, long FrameReadyTick,
    long DrawTick, long ReadbackTick, long Offset, int ExpectedRgb, int? ActualRgb, bool PixelMatch,
    int PendingBefore, int PendingAfter, int FramesReady, int FramesDrawn, int ReadyFramesSkipped);

internal sealed class PaintObservation : IDisposable
{
    private const int PaintRow = 2;
    private const int PaintColumn = 0;
    private readonly SessionController controller;
    private readonly TerminalView terminal;
    private readonly int index;
    private readonly string marker;
    private readonly long initialOffset;
    private readonly HashSet<long> readyFrames = [];
    private readonly Lock drawnGate = new();
    private readonly HashSet<long> drawnFrames = [];
    private readonly TaskCompletionSource<DrawSample> draw = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private long readyTick;

    private sealed record DrawSample(long Tick, long ReadbackTick, long Offset, int ExpectedRgb, int? ActualRgb);

    public PaintObservation(SessionController controller, TerminalView terminal, int index)
    {
        this.controller = controller;
        this.terminal = terminal;
        this.index = index;
        marker = "PAINT " + index.ToString(CultureInfo.InvariantCulture);
        initialOffset = controller.Frame?.Offset ?? -1;
        controller.Changed += OnFrameReady;
        controller.OutputChanged += OnFrameReady;
        terminal.PerfDrawn = OnDraw;
    }

    public async Task<PaintSample> MeasureAsync(TimeSpan timeout)
    {
        var pendingBefore = controller.PendingInputs;
        var submit = Stopwatch.GetTimestamp();
        await terminal.DispatchInputAsync("paint " + index.ToString(CultureInfo.InvariantCulture) + "\r");
        var writeCompleted = Stopwatch.GetTimestamp();
        var pendingAfter = controller.PendingInputs;
        DrawSample? result = null;
        try { result = await draw.Task.WaitAsync(timeout); }
        catch (TimeoutException) { }
        lock (drawnGate)
        {
            var match = result is not null && IsExpectedAnsiColor(result.ExpectedRgb) && result.ExpectedRgb == result.ActualRgb;
            return new PaintSample(index, submit, writeCompleted, readyTick, result?.Tick ?? 0, result?.ReadbackTick ?? 0,
                result?.Offset ?? -1, result?.ExpectedRgb ?? -1, result?.ActualRgb, match, pendingBefore, pendingAfter,
                readyFrames.Count, drawnFrames.Count, readyFrames.Count(offset => !drawnFrames.Contains(offset)));
        }
    }

    private void OnFrameReady()
    {
        if (controller.Frame is not { } frame || frame.Offset <= initialOffset || !readyFrames.Add(frame.Offset))
            return;
        if (readyTick == 0 && IsMarker(frame))
            readyTick = Stopwatch.GetTimestamp();
    }

    private void OnDraw(TerminalFrame frame, SKSurface? surface, SKMatrix matrix, long tick)
    {
        if (frame.Offset <= initialOffset || draw.Task.IsCompleted)
            return;
        lock (drawnGate)
            drawnFrames.Add(frame.Offset);
        if (!IsMarker(frame))
            return;
        var run = frame.Runs.FirstOrDefault(run => run.Row == PaintRow && run.Column == PaintColumn);
        var expected = run?.Background ?? -1;
        var pixel = ReadPixel(surface, matrix);
        draw.TrySetResult(new DrawSample(tick, Stopwatch.GetTimestamp(), frame.Offset, expected, pixel));
    }

    private bool IsMarker(TerminalFrame frame) =>
        string.Equals(PerformanceProbe.TextAt(frame, PaintRow).Trim(), marker, StringComparison.Ordinal);

    private bool IsExpectedAnsiColor(int rgb)
    {
        if (rgb < 0)
            return false;
        var red = (rgb >> 16) & 255;
        var green = (rgb >> 8) & 255;
        var blue = rgb & 255;
        return index % 2 == 0 ? red > green && red > blue : green > red && green > blue;
    }

    private static int? ReadPixel(SKSurface? surface, SKMatrix matrix)
    {
        if (surface is null)
            return null;
        var pixel = matrix.MapPoint(TerminalPainter.X(PaintColumn) + 1, TerminalPainter.Y(PaintRow) + 17);
        using var bitmap = new SKBitmap(1, 1, SKColorType.Bgra8888, SKAlphaType.Premul);
        if (!surface.ReadPixels(bitmap.Info, bitmap.GetPixels(), bitmap.RowBytes, (int)pixel.X, (int)pixel.Y))
            return null;
        return (int)((uint)bitmap.GetPixel(0, 0) & 0xFFFFFF);
    }

    public void Dispose()
    {
        controller.Changed -= OnFrameReady;
        controller.OutputChanged -= OnFrameReady;
        terminal.PerfDrawn = null;
    }
}
