using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using AL.Session.Contracts;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;

namespace AL.Desktop;

internal sealed record LifecycleReport(bool Passed, string? Error, string Mode,
    Guid Generation = default, Guid Session = default, int ProcessId = 0, long StartedUtcTicks = 0,
    long Epoch = 0, long Counter = 0, long Offset = 0, int OwnerProcessId = 0,
    long OwnerStartedUtcTicks = 0, double DrawMilliseconds = 0, bool CanWrite = false);

[JsonSerializable(typeof(LifecycleReport))]
internal sealed partial class LifecycleJson : JsonSerializerContext;

internal static class LifecycleProbe
{
    private static readonly TimeSpan Budget = TimeSpan.FromSeconds(12);

    internal static Window Window(IClassicDesktopStyleApplicationLifetime lifetime, string mode, string reportPath)
    {
        lifetime.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var window = new TerminalWindow(diagnostic: true) { ShowActivated = false, ShowInTaskbar = false };
        var exitCode = 1;
        window.Closed += (_, _) => lifetime.Shutdown(exitCode);
        window.Opened += async (_, _) =>
        {
            try
            {
                var report = await RunAndReportAsync(window, mode, reportPath);
                if (report.Passed && mode == "watch")
                    report = await ObserveAndReportAsync(window, report, reportPath + ".observer.json");
                exitCode = report.Passed ? 0 : 1;
                if (!report.Passed || mode != "hold")
                    window.Close();
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
            {
                exitCode = 2;
                window.Close();
            }
        };
        return window;
    }

    private static async Task<LifecycleReport> RunAndReportAsync(TerminalWindow window, string mode, string reportPath)
    {
        await using var file = new FileStream(reportPath, FileMode.CreateNew);
        var controller = window.Controller;
        var terminal = window.Terminal;
        var stage = "test_bundle";
        var expected = Guid.Empty;
        var reconnect = mode is "return" or "takeover";
        LifecycleReport report;
        try
        {
            Require(Guid.TryParse(Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE"), out var instance) &&
                instance != Guid.Empty && File.Exists(Path.Combine(AppContext.BaseDirectory, "AL.SessionProbe.exe")) &&
                File.Exists(Path.Combine(AppContext.BaseDirectory, "TerminalFixture.exe")));
            if (reconnect)
                Require(Guid.TryParse(Environment.GetEnvironmentVariable("AL_TEST_EXPECTED_SESSION"), out expected) && expected != Guid.Empty);

            stage = "connect";
            await controller.StartAsync();
            Require(controller.Connected);
            if (reconnect)
            {
                stage = "match_session";
                Require(controller.Sessions is [var candidate] && candidate.Id == expected && candidate.Shell == "cmd" && !candidate.Exited);
                stage = "fixture_ticks";
                var initial = await WaitAsync(terminal, frame => Counter(frame) > 0, () => controller.AttachAsync(expected));
                Require(controller.Current is { CanWrite: false });
                var later = await WaitAsync(terminal, frame => Counter(frame) > Counter(initial.Frame));
                stage = "take_control";
                var before = Current(controller);
                await controller.TakeAsync();
                var writer = Current(controller);
                Require(writer.CanWrite && writer.Epoch > before.Epoch);
                if (mode == "takeover")
                    await Task.Delay(TimeSpan.FromMilliseconds(1200));
                stage = "stop_ticks";
                var stopped = await WaitAsync(terminal, frame => HasLine(frame, "TICK STOP count="),
                    () => controller.WriteAsync("stop\r", writer.Id, writer.Epoch));
                stage = "return_ack";
                var returned = await WaitAsync(terminal, frame => HasLine(frame, "KEY ACK RETURN"),
                    () => controller.WriteAsync("key RETURN\r", writer.Id, writer.Epoch));
                report = Record(controller, writer, mode, Math.Max(Counter(stopped.Frame), Counter(later.Frame)), returned);
                stage = "close";
                await controller.CloseAsync(writer.Id, writer.Epoch);
                Require(controller.Current is null && controller.Sessions.All(session => session.Id != writer.Id));
            }
            else
            {
                stage = "empty_host";
                Require(controller.Sessions.Count == 0);
                stage = "cmd_prompt";
                await WaitAsync(terminal, frame => Lines(frame).Any(line => line.TrimEnd().EndsWith('>')),
                    () => controller.CreateAsync("cmd", terminal.GridSize));
                var writer = Current(controller);
                Require(writer.CanWrite);
                stage = "fixture_ready";
                await WaitAsync(terminal, frame => HasLine(frame, "FIXTURE READY token=A "),
                    () => controller.WriteAsync(".\\TerminalFixture.exe A\r", writer.Id, writer.Epoch));
                stage = "fixture_ticks";
                var result = await WaitAsync(terminal, frame => Counter(frame) >= 3,
                    () => controller.WriteAsync("tick\r", writer.Id, writer.Epoch));
                report = Record(controller, writer, mode, Counter(result.Frame), result);
            }
        }
        catch (Exception)
        {
            report = new LifecycleReport(false, stage, mode);
        }
        await JsonSerializer.SerializeAsync(file, report, LifecycleJson.Default.LifecycleReport);
        return report;
    }

    private static async Task<LifecycleReport> ObserveAndReportAsync(TerminalWindow window, LifecycleReport first, string path)
    {
        await using var file = new FileStream(path, FileMode.CreateNew);
        var controller = window.Controller;
        var terminal = window.Terminal;
        var started = Stopwatch.GetTimestamp();
        var budget = TimeSpan.FromSeconds(30);
        var result = first with { Passed = false, Error = "observer_timeout", Mode = "observer" };
        try
        {
            while (Stopwatch.GetElapsedTime(started) < budget)
            {
                if (controller.Generation == first.Generation &&
                    controller.Current is { CanWrite: false, Exited: false } observer &&
                    observer.Id == first.Session && observer.Epoch > first.Epoch && !terminal.CanWrite)
                {
                    var remaining = budget - Stopwatch.GetElapsedTime(started);
                    if (remaining <= TimeSpan.Zero)
                        break;
                    var sample = await DesktopProbe.DrawAsync(terminal,
                        frame => frame.Offset > first.Offset && Counter(frame) > first.Counter,
                        () => Task.CompletedTask, remaining);
                    if (controller.Current == observer && !terminal.CanWrite)
                        result = Record(controller, observer, "observer", Counter(sample.Frame), sample);
                    break;
                }
                await Task.Delay(20);
            }
        }
        catch (TimeoutException) { }
        await JsonSerializer.SerializeAsync(file, result, LifecycleJson.Default.LifecycleReport);
        return result;
    }

    private static Task<(TerminalFrame Frame, double Milliseconds)> WaitAsync(TerminalView terminal,
        Func<TerminalFrame, bool> predicate, Func<Task>? update = null) =>
        DesktopProbe.DrawAsync(terminal, predicate, update ?? (() => Task.CompletedTask), Budget);

    private static LifecycleReport Record(SessionController controller, SessionInfo session, string mode, long counter,
        (TerminalFrame Frame, double Milliseconds) sample) =>
        new(true, null, mode, controller.Generation, session.Id, session.ProcessId, session.StartedUtcTicks,
            session.Epoch, counter, sample.Frame.Offset, controller.OwnerProcessId, controller.OwnerStartedUtcTicks,
            sample.Milliseconds, session.CanWrite);

    private static SessionInfo Current(SessionController controller) =>
        controller.Current ?? throw new InvalidOperationException();

    private static void Require(bool expected)
    {
        if (!expected)
            throw new InvalidOperationException();
    }

    private static bool HasLine(TerminalFrame frame, string prefix) =>
        Lines(frame).Any(line => line.TrimStart().StartsWith(prefix, StringComparison.Ordinal));

    private static long Counter(TerminalFrame frame) =>
        Lines(frame).Select(line => line.Trim()).Where(line => line.StartsWith("TICK ", StringComparison.Ordinal))
            .Select(line => long.TryParse(line.AsSpan(5), NumberStyles.None, CultureInfo.InvariantCulture, out var value) ? value : 0)
            .DefaultIfEmpty().Max();

    private static IEnumerable<string> Lines(TerminalFrame frame) =>
        frame.Runs.GroupBy(run => run.Row).Select(row =>
            string.Concat(row.OrderBy(run => run.Column).Select(run => run.Text)));
}
