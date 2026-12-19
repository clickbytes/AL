using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using AL.Session.Contracts;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;

namespace AL.Desktop;

internal sealed record PerformanceReport(bool Passed, string? Error, string Mode, long Frequency,
    long MainTick, long ReadyTick, int ProcessId, PaintSample[] Samples, Guid Instance, long PromptTick, int? CpuRate,
    Guid Generation, int OwnerProcessId, long OwnerStartedUtcTicks);

[JsonSerializable(typeof(PerformanceReport))]
internal sealed partial class PerformanceJson : JsonSerializerContext;

internal static class PerformanceProbe
{
    private static readonly TimeSpan Budget = TimeSpan.FromSeconds(12);

    internal static Window Window(IClassicDesktopStyleApplicationLifetime lifetime, string mode, string reportPath)
    {
        lifetime.ShutdownMode = Avalonia.Controls.ShutdownMode.OnExplicitShutdown;
        var window = new TerminalWindow(diagnostic: true) { ShowActivated = false, ShowInTaskbar = false };
        var exitCode = 2;
        window.Closed += (_, _) => lifetime.Shutdown(exitCode);
        window.Opened += async (_, _) =>
        {
            try
            {
                await using var file = new FileStream(reportPath, FileMode.CreateNew);
                var report = await RunAsync(window, mode, reportPath);
                await JsonSerializer.SerializeAsync(file, report, PerformanceJson.Default.PerformanceReport);
                exitCode = report.Passed ? 0 : 1;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException) { }
            window.Close();
        };
        return window;
    }

    private static async Task<PerformanceReport> RunAsync(TerminalWindow window, string mode, string reportPath)
    {
        var controller = window.Controller;
        var terminal = window.Terminal;
        var samples = new List<PaintSample>();
        var stage = "test_bundle";
        long ready = 0;
        long prompt = 0;
        int? cpuRate = null;
        Guid instance = Guid.Empty;
        SessionInfo? owner = null;
        try
        {
            Require(Guid.TryParse(Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE"), out instance) &&
                instance != Guid.Empty && File.Exists(Path.Combine(AppContext.BaseDirectory, "AL.SessionProbe.exe")) &&
                File.Exists(Path.Combine(AppContext.BaseDirectory, "TerminalFixture.exe")));
            stage = "connect_empty";
            await controller.StartAsync();
            Require(controller.Connected && controller.Sessions.Count == 0);

            stage = "cmd_prompt";
            await DesktopProbe.DrawAsync(terminal, frame =>
            {
                if (!Prompt(frame))
                    return false;
                Interlocked.CompareExchange(ref prompt, Stopwatch.GetTimestamp(), 0);
                return true;
            }, async () =>
            {
                await controller.CreateAsync("cmd", terminal.GridSize);
                owner = controller.Current;
            }, Budget);
            Require(owner is { CanWrite: true } && controller.CanWrite && terminal.CanWrite);
            ready = Stopwatch.GetTimestamp();

            if (mode == "start")
            {
                // A slow launch must still be measurable. Sample only after readiness.
                using (new FileStream(reportPath + ".ready", FileMode.CreateNew)) { }
                await Task.Delay(TimeSpan.FromSeconds(1));
            }
            else if (mode == "idle")
                await Task.Delay(TimeSpan.FromSeconds(120));
            else
            {
                stage = "fixture_ready";
                await DesktopProbe.DrawAsync(terminal, frame => HasLine(frame, "FIXTURE READY token=A "),
                    () => terminal.DispatchInputAsync(".\\TerminalFixture.exe A\r"), Budget);
                stage = "load_ready";
                var loaded = await DesktopProbe.DrawAsync(terminal, frame => HasLine(frame, "LOAD READY cpu="),
                    () => terminal.DispatchInputAsync("load\r"), Budget);
                var rate = Lines(loaded.Frame).Select(line => line.Trim())
                    .Last(line => line.StartsWith("LOAD READY cpu=", StringComparison.Ordinal));
                cpuRate = int.Parse(rate.AsSpan("LOAD READY cpu=".Length), System.Globalization.CultureInfo.InvariantCulture);
                Require(cpuRate is 0 or 500);
                await Task.Delay(TimeSpan.FromSeconds(2));
                stage = "paint";
                var next = Stopwatch.GetTimestamp();
                for (var index = 0; index <= 64; index++)
                {
                    var remaining = Stopwatch.GetElapsedTime(Stopwatch.GetTimestamp(), next);
                    if (remaining > TimeSpan.Zero)
                        await Task.Delay(remaining);
                    using var paint = new PaintObservation(controller, terminal, index);
                    var sample = await paint.MeasureAsync(Budget);
                    samples.Add(sample);
                    if (sample.DrawTick == 0)
                        break;
                    var milliseconds = 130 + (index * 17 % 41);
                    next = sample.SubmitTick + milliseconds * Stopwatch.Frequency / 1000;
                }
                stage = "pixel_mismatch";
                Require(samples.Count == 65 && samples.All(sample => sample.PixelMatch));
                // Keep the last measured frame on screen while the compositor presents it.
                // This hold is outside every input-to-pixel measurement.
                await Task.Delay(250);
            }
            stage = "";
        }
        catch (Exception) { }
        finally
        {
            if (owner is not null)
            {
                await controller.CloseAsync(owner.Id, owner.Epoch);
                if (controller.Current is not null && stage.Length == 0)
                    stage = "close";
            }
        }
        return new PerformanceReport(stage.Length == 0, stage.Length == 0 ? null : stage, mode,
            Stopwatch.Frequency, Program.MainTick, ready, Environment.ProcessId, samples.ToArray(), instance, prompt, cpuRate,
            controller.Generation, controller.OwnerProcessId, controller.OwnerStartedUtcTicks);
    }

    private static void Require(bool expected)
    {
        if (!expected)
            throw new InvalidOperationException();
    }

    private static bool Prompt(TerminalFrame frame) =>
        Lines(frame).Any(line => line.TrimEnd().EndsWith('>'));

    private static bool HasLine(TerminalFrame frame, string prefix) =>
        Lines(frame).Any(line => line.TrimStart().StartsWith(prefix, StringComparison.Ordinal));

    internal static string TextAt(TerminalFrame frame, int row) => string.Concat(frame.Runs
        .Where(run => run.Row == row).OrderBy(run => run.Column).Select(run => run.Text));

    private static IEnumerable<string> Lines(TerminalFrame frame) => frame.Runs.GroupBy(run => run.Row)
        .Select(row => string.Concat(row.OrderBy(run => run.Column).Select(run => run.Text)));
}
