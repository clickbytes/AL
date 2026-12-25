using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using AL.Session.Contracts;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media.Imaging;
using SkiaSharp;

namespace AL.Desktop;

internal sealed record ShellSample(string Shell, Guid Generation, Guid Session, long FrameOffset, double DrawMilliseconds);
internal sealed record DesktopReport(bool Passed, string? Error, double? SyntheticDrawMilliseconds,
    bool? SyntheticPixelsMatch, ShellSample[] Shells);

[JsonSerializable(typeof(DesktopReport))]
internal sealed partial class DesktopReportJson : JsonSerializerContext;

internal static class DesktopProbe
{
    public static Window Window(IClassicDesktopStyleApplicationLifetime lifetime, bool live, string reportPath)
    {
        var terminal = new TerminalView();
        var window = new Window
        {
            Title = "AL’s Terminal — Diagnostic",
            Width = 820,
            Height = 410,
            ShowActivated = false,
            ShowInTaskbar = false,
            Content = terminal
        };
        window.Opened += async (_, _) =>
        {
            var shells = new List<ShellSample>();
            double? draw = null;
            bool? pixels = null;
            string? error = null;
            try
            {
                if (live)
                {
                    await ShellAsync(terminal, shells, "powershell",
                        "[Console]::WriteLine(('AL_' + 'DESKTOP_PS_01'))\r", "AL_DESKTOP_PS_01");
                    await ShellAsync(terminal, shells, "cmd", "echo AL^_DESKTOP_CMD_01\r", "AL_DESKTOP_CMD_01");
                }
                else
                {
                    var fixture = new TerminalFrame(7, 36, 12, 4, 2, true, false, false,
                        [new TerminalRun(0, 0, "PS>  color · TEST", 0xDDE6EE, 0x374858, 5)], ["earlier output"]);
                    var sample = await DrawAsync(terminal, frame => frame.Offset == fixture.Offset, () =>
                    {
                        terminal.Show(fixture);
                        return Task.CompletedTask;
                    }, TimeSpan.FromSeconds(8));
                    draw = sample.Milliseconds;
                    pixels = VerifyPixels(terminal);
                    if (pixels != true)
                        error = "Unexpected synthetic render pixels";
                    await FailureLogProbe.RunAsync();
                }
            }
            catch (Exception exception)
            {
                error = exception.Message;
            }
            try
            {
                var report = new DesktopReport(error is null, error, draw, pixels, shells.ToArray());
                await WriteReportAsync(reportPath, report);
                lifetime.Shutdown(report.Passed ? 0 : 1);
            }
            catch (IOException)
            {
                lifetime.Shutdown(2);
            }
            catch (UnauthorizedAccessException)
            {
                lifetime.Shutdown(2);
            }
        };
        return window;
    }

    private static async Task ShellAsync(TerminalView terminal, List<ShellSample> samples,
        string shell, string command, string marker)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(16));
        var token = timeout.Token;
        await using var connection = await Connection.OpenAsync(token);
        var grid = terminal.GridSize;
        var session = await connection.CreateAsync(shell, grid.Columns, grid.Rows, token);
        try
        {
            TerminalFrame? initial = null;
            while (initial is null || !initial.Runs.Any(run => run.Text.Contains('>')))
            {
                initial = (await connection.ReadAsync(session.Id, -1, token)).Frame;
                await Task.Delay(20, token);
            }
            var result = await DrawAsync(terminal, frame => ContainsMarker(frame, marker), async () =>
            {
                await connection.WriteAsync(session.Id, session.Epoch, command, token);
                var offset = -1L;
                while (true)
                {
                    token.ThrowIfCancellationRequested();
                    var update = await connection.ReadAsync(session.Id, offset, token);
                    if (update.Frame is { } frame)
                    {
                        offset = frame.Offset;
                        terminal.Show(frame);
                        if (ContainsMarker(frame, marker))
                            return;
                    }
                    await Task.Delay(10, token);
                }
            }, TimeSpan.FromSeconds(5));
            samples.Add(new ShellSample(shell, connection.Generation, session.Id, result.Frame.Offset, result.Milliseconds));
        }
        finally
        {
            using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            await connection.CloseAsync(session.Id, session.Epoch, cleanup.Token);
        }
    }

    private static bool ContainsMarker(TerminalFrame frame, string marker) =>
        frame.Runs.GroupBy(run => run.Row).Any(row =>
            string.Concat(row.OrderBy(run => run.Column).Select(run => run.Text)).Contains(marker, StringComparison.Ordinal));

    internal static async Task<(TerminalFrame Frame, double Milliseconds)> DrawAsync(TerminalView terminal,
        Func<TerminalFrame, bool> predicate, Func<Task> update, TimeSpan timeout)
    {
        var completion = new TaskCompletionSource<(TerminalFrame, double)>(TaskCreationOptions.RunContinuationsAsynchronously);
        var start = Stopwatch.GetTimestamp();
        TerminalFrame? last = null;
        terminal.Drawn += Observe;
        try
        {
            await update();
            return await completion.Task.WaitAsync(timeout);
        }
        catch (TimeoutException failure)
        {
            throw new TimeoutException($"The expected text was not drawn. Last frame{(last is { Alternate: true } ? ", alternate screen" : "")}: " + string.Join(" / ",
                last?.Runs.GroupBy(run => run.Row).Select(row => string.Concat(row.OrderBy(run => run.Column)
                    .Select(run => run.Text)).TrimEnd()) ?? []), failure);
        }
        finally
        {
            terminal.Drawn -= Observe;
        }

        void Observe(TerminalFrame frame)
        {
            last = frame;
            if (predicate(frame))
                completion.TrySetResult((frame, Stopwatch.GetElapsedTime(start).TotalMilliseconds));
        }
    }

    private static bool VerifyPixels(TerminalView terminal)
    {
        using var target = new RenderTargetBitmap(new PixelSize((int)terminal.Bounds.Width, (int)terminal.Bounds.Height), new Vector(96, 96));
        target.Render(terminal);
        using var image = new MemoryStream();
        target.Save(image);
        image.Position = 0;
        using var decoded = SKBitmap.Decode(image);
        return decoded is not null &&
            decoded.GetPixel(2, 2) == SKColor.Parse("#15191F") &&
            decoded.GetPixel((int)TerminalPainter.X(0) + 1, (int)TerminalPainter.Y(0)) == SKColor.Parse("#374858") &&
            decoded.GetPixel((int)TerminalPainter.X(4), (int)TerminalPainter.Y(2) + 2) == SKColor.Parse("#91DEC5");
    }

    private static async Task WriteReportAsync(string path, DesktopReport report)
    {
        await using var file = new FileStream(path, FileMode.CreateNew);
        await JsonSerializer.SerializeAsync(file, report, DesktopReportJson.Default.DesktopReport);
    }
}
