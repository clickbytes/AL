using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using AL.Session.Contracts;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;

namespace AL.Desktop;

internal sealed record EchoSample(string Nonce, long Submit, long WriteCompleted, long FrameReady,
    long Drawn, long ProducerOffset, int Duplicates, bool Timeout);
internal sealed record EchoGroup(string Mode, int TargetMs, List<EchoSample> Samples)
{
    public int Lost => Samples.Count(s => s.Drawn == 0);
    public int Duplicates => Samples.Sum(s => s.Duplicates);
    public double? MedianMs => Percentile(.5);
    public double? P95Ms => Percentile(.95);
    public double? MaxMs => Percentile(1);
    public bool MeetsTarget => Samples.Count == 200 && Lost == 0 && Duplicates == 0 && P95Ms < TargetMs;

    private double? Percentile(double quantile)
    {
        var times = Samples.Where(s => s.Drawn > 0).Select(s =>
            Stopwatch.GetElapsedTime(s.Submit, s.Drawn).TotalMilliseconds).Order().ToArray();
        return times.Length == 0 ? null : times[(int)Math.Ceiling(quantile * times.Length) - 1];
    }
}

internal sealed class ContentionReport
{
    public string? Error { get; set; }
    public long Frequency => Stopwatch.Frequency;
    public int DesktopPid => Environment.ProcessId;
    public int LogicalProcessors => Environment.ProcessorCount;
    public string? Instance => Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE");
    public Guid Generation { get; set; }
    public int HostPid { get; set; }
    public List<SessionInfo> Shells { get; } = [];
    public double Scaling { get; set; }
    public int Columns { get; set; }
    public int Rows { get; set; }
    public string Schedule => "Two CMD panes, warmed, sequential line ACK to Skia draw, 200 idle then 200 during 1000 x 12 ANSI CR rows with 10 ms sleep per batch. No physical display timing.";
    public int TimeoutMs => 2000;
    public long BurstSubmit { get; set; }
    public long BurstFirstDraw { get; set; }
    public long BurstLastOffset { get; set; }
    public long BurstLastProgress { get; set; }
    public long BurstEndReceived { get; set; }
    public long BurstEndDraw { get; set; }
    public double? BurstElapsedMs { get; set; }
    public bool? BurstProgressAfterSamples { get; set; }
    public string? BurstTimeoutStage { get; set; }
    public List<EchoGroup> Groups { get; } = [];
    public bool Passed => Error is null && Groups.Count == 2 && Groups.All(g => g.MeetsTarget);
}

[JsonSerializable(typeof(ContentionReport))]
internal sealed partial class ContentionJson : JsonSerializerContext;

internal static class ContentionProbe
{
    private static readonly TimeSpan Budget = TimeSpan.FromSeconds(15);

    internal static Window Window(IClassicDesktopStyleApplicationLifetime lifetime, string path)
    {
        lifetime.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*") };
        var window = new Window { Width = 1120, Height = 520, Content = grid, CanResize = false,
            ShowActivated = false, Title = "AL contention lab" };
        var exit = 2;
        window.Closed += (_, _) => lifetime.Shutdown(exit);
        window.Opened += async (_, _) =>
        {
            try
            {
                await using var file = new FileStream(path, FileMode.CreateNew);
                var report = new ContentionReport { Scaling = window.RenderScaling };
                try { await RunAsync(grid, report); }
                catch (Exception ex) { report.Error = ex.GetType().Name + ": " + ex.Message; }
                await JsonSerializer.SerializeAsync(file, report, ContentionJson.Default.ContentionReport);
                exit = report.Passed ? 0 : 1;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
            window.Close();
        };
        return window;
    }

    private static async Task RunAsync(Grid grid, ContentionReport report)
    {
        if (!Guid.TryParse(report.Instance, out var instance) || instance == Guid.Empty ||
            !File.Exists(Path.Combine(AppContext.BaseDirectory, "AL.SessionProbe.exe")) ||
            !File.Exists(Path.Combine(AppContext.BaseDirectory, "TerminalFixture.exe")))
            throw new InvalidOperationException("Isolated lab bundle required.");
        await using var load = new Pane(grid, 0);
        await using var echo = new Pane(grid, 1);
        await load.StartAsync("A", report);
        await echo.StartAsync("B", report);
        for (int i = 0; i < 5; i++)
            if ((await echo.SampleAsync($"warm{i}", load, report.TimeoutMs)).Timeout)
                throw new TimeoutException("Warmup");
        await MeasureAsync("idle", 50);

        var nonce = Guid.NewGuid().ToString("N");
        var startMarker = $"BURST {nonce}";
        var endMarker = $"DONE {nonce}";
        var first = new TaskCompletionSource<long>(TaskCreationOptions.RunContinuationsAsynchronously);
        var end = new TaskCompletionSource<long>(TaskCreationOptions.RunContinuationsAsynchronously);
        load.Received = frame =>
        {
            if (frame.Offset > report.BurstLastOffset)
            {
                report.BurstLastOffset = frame.Offset;
                report.BurstLastProgress = Stopwatch.GetTimestamp();
            }
            if (report.BurstEndReceived == 0 && ContainsText(frame, endMarker))
                report.BurstEndReceived = Stopwatch.GetTimestamp();
        };
        load.View.PerfDrawn = (frame, _, _, tick) =>
        {
            if (!first.Task.IsCompleted && ContainsText(frame, startMarker))
                first.TrySetResult(tick);
            if (ContainsText(frame, endMarker))
                end.TrySetResult(tick);
        };
        report.BurstSubmit = Stopwatch.GetTimestamp();
        await load.View.DispatchInputAsync($"burst {nonce}\r");
        report.BurstFirstDraw = await first.Task.WaitAsync(Budget);
        await MeasureAsync("burst", 100);
        var samples = report.Groups[1].Samples;
        try
        {
            report.BurstEndDraw = await end.Task.WaitAsync(TimeSpan.FromSeconds(45));
        }
        catch (TimeoutException)
        {
            // This client cannot prove whether an absent DONE was written by the fixture.
            report.BurstTimeoutStage = report.BurstEndReceived != 0 ? "received-not-drawn" : "producer-unconfirmed";
            throw;
        }
        finally
        {
            load.Received = null;
            report.BurstElapsedMs = Stopwatch.GetElapsedTime(report.BurstSubmit).TotalMilliseconds;
            report.BurstProgressAfterSamples = report.BurstLastOffset > samples[^1].ProducerOffset;
        }
        if (samples[^1].Drawn > report.BurstEndDraw || samples[0].ProducerOffset == samples[^1].ProducerOffset)
            throw new InvalidOperationException("Insufficient overlap with the producer.");

        async Task MeasureAsync(string mode, int target)
        {
            var group = new EchoGroup(mode, target, []);
            report.Groups.Add(group);
            for (int index = 0; index < 200; index++)
            {
                group.Samples.Add(await echo.SampleAsync($"{mode}-{index:D3}", load, report.TimeoutMs));
                if (group.Lost >= 3) throw new TimeoutException("Three missing acknowledgments.");
            }
        }
    }

    private static bool ContainsText(TerminalFrame frame, string value) =>
        frame.Runs.Select(run => run.Row).Distinct().Any(row =>
            PerformanceProbe.TextAt(frame, row).Contains(value, StringComparison.Ordinal));

    private sealed class Pane : IAsyncDisposable
    {
        private readonly SessionController controller = new();
        internal TerminalView View { get; } = new();
        internal Action<TerminalFrame>? Received { get; set; }

        internal Pane(Grid grid, int column)
        {
            Grid.SetColumn(View, column);
            grid.Children.Add(View);
            controller.Changed += Update;
            controller.OutputChanged += Update;
            View.Input += async text =>
            {
                if (controller.ActiveWriter is not { } target || !await controller.WriteAsync(text, target))
                    throw new InvalidOperationException("Input refused.");
            };
        }

        private void Update()
        {
            if (controller.Frame is { } frame) Received?.Invoke(frame);
            View.CanWrite = controller.CanWrite;
            View.Show(controller.Frame);
        }

        internal async Task StartAsync(string token, ContentionReport report)
        {
            await controller.StartAsync();
            if (!controller.Connected || controller.Sessions.Count != report.Shells.Count ||
                (report.Shells.Count > 0 && controller.Generation != report.Generation))
                throw new InvalidOperationException("Unexpected lab host.");
            report.Generation = controller.Generation;
            report.HostPid = controller.OwnerProcessId;
            var size = View.GridSize;
            if (size.Columns < 54 || size.Rows < 8 ||
                (report.Shells.Count > 0 && size != (report.Columns, report.Rows)))
                throw new InvalidOperationException("Invalid grid.");
            (report.Columns, report.Rows) = size;
            await DesktopProbe.DrawAsync(View, frame => frame.Runs.Any(r => r.Text.TrimEnd().EndsWith('>')),
                () => controller.CreateAsync("cmd", size), Budget);
            report.Shells.Add(controller.Current ?? throw new InvalidOperationException("Shell creation failed."));
            await DesktopProbe.DrawAsync(View, frame => frame.Runs.Any(r =>
                r.Text.Contains($"FIXTURE READY token={token} ", StringComparison.Ordinal)),
                () => View.DispatchInputAsync($".\\TerminalFixture.exe {token}\r"), Budget);
        }

        internal async Task<EchoSample> SampleAsync(string nonce, Pane producer, int timeout)
        {
            var marker = "KEY ACK " + nonce;
            var draw = new TaskCompletionSource<long>(TaskCreationOptions.RunContinuationsAsynchronously);
            long ready = 0;
            int duplicates = 0;
            void Observe()
            {
                if (controller.Frame is not { } frame) return;
                var matches = frame.Runs.Count(r => r.Column == 0 && r.Text.TrimEnd() == marker);
                if (matches == 0) return;
                if (ready == 0) ready = Stopwatch.GetTimestamp();
                duplicates = Math.Max(duplicates, matches - 1);
            }
            controller.Changed += Observe;
            controller.OutputChanged += Observe;
            View.PerfDrawn = (frame, _, _, tick) =>
            {
                if (frame.Runs.Any(r => r.Column == 0 && r.Text.TrimEnd() == marker))
                    draw.TrySetResult(tick);
            };
            try
            {
                var submit = Stopwatch.GetTimestamp();
                await View.DispatchInputAsync($"key {nonce}\r");
                var write = Stopwatch.GetTimestamp();
                long drawn = 0;
                try { drawn = await draw.Task.WaitAsync(TimeSpan.FromMilliseconds(timeout)); }
                catch (TimeoutException) { }
                return new(nonce, submit, write, ready, drawn, producer.controller.Frame?.Offset ?? -1, duplicates, drawn == 0);
            }
            finally
            {
                View.PerfDrawn = null;
                controller.Changed -= Observe;
                controller.OutputChanged -= Observe;
            }
        }

        public async ValueTask DisposeAsync()
        {
            Received = null;
            View.PerfDrawn = null;
            try
            {
                if (controller.Current is { } current)
                    await controller.CloseAsync(current.Id, current.Epoch);
            }
            finally { await controller.DisposeAsync(); }
        }
    }
}
