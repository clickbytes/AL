using System.Diagnostics;
using System.Runtime.CompilerServices;
using AL.FailureLog;
using AL.Session.Contracts;
using AL.Session.Transport;
using AL.SessionHost;
using AL.SessionHost.Tests;

internal static class HostFailureLogChecks
{
    /// <summary>Makes this program a host that dies on a thread of its own and writes into the named file.</summary>
    internal const string CrashProbe = "AL_HOST_CRASH_PROBE";

    internal static async Task RunAsync()
    {
        using var limit = new CancellationTokenSource(CheckLimits.Hang * 2);
        var ct = limit.Token;
        var folder = Directory.CreateTempSubdirectory("al-host-log-");
        try
        {
            await SurvivedAsync(Path.Combine(folder.FullName, "survived.log"), ct);
            await EndingAsync(Path.Combine(folder.FullName, "ending.log"));
            await ListenerAsync(Path.Combine(folder.FullName, "listener.log"), ct);
            await FloodAsync(Path.Combine(folder.FullName, "flood.log"), ct);
            await CrashAsync(Path.Combine(folder.FullName, "crash.log"), ct);
        }
        catch
        {
            Console.WriteLine($"Failure log fixture kept at {folder.FullName}");
            throw;
        }
        folder.Delete(recursive: true);
        Console.WriteLine("PASS the failure log takes survived and fatal failures without messages and without blocking a reporter");
        await ProcessAsync(ct);
        Console.WriteLine("PASS a host process records why it cannot start, and a second host writes nothing");
    }

    internal static Task<int> DieAsync(string log) => HostFailureLog.RunAsync(new FailureLogFile(log, "probe"), async () =>
    {
        new Thread(() => throw new InvalidOperationException("secret")).Start();
        await Task.Delay(CheckLimits.Hang * 2);
        return 0;
    });

    private static async Task SurvivedAsync(string path, CancellationToken ct)
    {
        var file = new FailureLogFile(path, "test-build");
        var exit = await HostFailureLog.RunAsync(file, async () =>
        {
            HostFailures.Report("sessions.write", new IOException("secret"));
            await using (var host = new PipeHost())
            {
                host.Accepted = () => throw new NotSupportedException("secret");
                using var failing = await host.OpenAsync(false, ct);
                Check(await failing.ReadAsync(new byte[1], ct) == 0, "the failing connection ends");
                host.Accepted = () => throw new FileNotFoundException("secret");
                using var unreadable = await host.OpenAsync(true, ct);
                Check(await unreadable.ReadAsync(new byte[1], ct) == 0, "a connection without a readable installation ends");
            }
            var provider = new FakeProvider();
            var directory = new SessionDirectory(provider);
            var request = new Request("create", Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Text: "fake", Columns: 80, Rows: 24);
            await directory.HandleAsync(request, new(request.RequestId, request.Generation, request.Client), false, ct);
            provider.Opened[0].FinishDisposal = () => Task.FromException(new InvalidOperationException("secret"));
            await directory.ReapAsync(all: true);
            Unobserved();
            var waited = System.Diagnostics.Stopwatch.StartNew();
            while (waited.Elapsed < CheckLimits.Hang && !Read(path).Contains("host.unobserved", StringComparison.Ordinal))
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                await Task.Delay(50, ct);
            }
            return 7;
        });
        Check(exit == 7, "the exit code of the host");
        var text = Read(path);
        foreach (var operation in new[] { "sessions.write", "control.connection", "data.connection", "sessions.reap", "host.unobserved" })
            Check(text.Contains($"operation: {operation}\n", StringComparison.Ordinal), $"{operation} is recorded");
        Check(text.Contains(" build test-build ", StringComparison.Ordinal) &&
            !text.Contains("secret", StringComparison.Ordinal), "the build and no message");

        var length = new FileInfo(path).Length;
        HostFailures.Report("sessions.paste", new IOException());
        await Task.Delay(100, ct);
        Check(new FileInfo(path).Length == length, "nothing listens after the host has ended");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Unobserved()
    {
        var failed = Task.FromException(new InvalidOperationException("secret"));
        GC.KeepAlive(failed);
    }

    private static async Task EndingAsync(string path)
    {
        try
        {
            await HostFailureLog.RunAsync(new FailureLogFile(path, "test"), () =>
            {
                HostFailures.Report("sessions.start", new IOException());
                throw new InvalidDataException("secret");
            });
            throw new InvalidOperationException("the failure must leave the host");
        }
        catch (InvalidDataException) { }
        var text = Read(path);
        var earlier = text.IndexOf("operation: sessions.start", StringComparison.Ordinal);
        var last = text.IndexOf("operation: host.main\nSystem.IO.InvalidDataException", StringComparison.Ordinal);
        Check(earlier >= 0 && last > earlier && !text.Contains("secret", StringComparison.Ordinal),
            "what waited and what ended the host");
    }

    private static async Task ListenerAsync(string path, CancellationToken ct)
    {
        await HostFailureLog.RunAsync(new FailureLogFile(path, "test"), async () =>
        {
            await using var host = new PipeHost();
            host.Exhausted = true;
            using var last = await host.OpenAsync(false, ct);
            await Task.WhenAny(host.Workers).WaitAsync(ct);
            try { await host.StopAsync(); }
            catch (IOException) { }
            await Listeners.EndAsync(host.Workers);
            return 3;
        });
        Check(Read(path).Contains("operation: host.listen\nSystem.IO.IOException", StringComparison.Ordinal),
            "the fault of a listener");
    }

    private static async Task FloodAsync(string path, CancellationToken ct)
    {
        using var clock = new HeldClock();
        await HostFailureLog.RunAsync(new FailureLogFile(path, "test", clock), async () =>
        {
            HostFailures.Report("first", new IOException());
            await clock.Writing.Task.WaitAsync(ct);
            // The writer cannot continue, so these return only if a report does not wait for the disk.
            await Task.Run(() =>
            {
                for (var i = 0; i < 1000; i++) HostFailures.Report($"flood-{i}", new IOException());
            }, ct).WaitAsync(CheckLimits.Hang, ct);
            clock.Release.Set();
            return 0;
        });
        var entries = Read(path).Split("operation: ").Length - 1;
        Check(entries == HostFailureLog.Waiting + 1, $"a flood keeps a bounded number of entries, not {entries}");
    }

    private static async Task CrashAsync(string path, CancellationToken ct)
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true
        };
        start.Environment[CrashProbe] = path;
        using var child = Process.Start(start)!;
        var output = Task.WhenAll(child.StandardError.ReadToEndAsync(ct), child.StandardOutput.ReadToEndAsync(ct));
        try { await child.WaitForExitAsync(ct); }
        finally { if (!child.HasExited) child.Kill(); }
        await output;
        var text = Read(path);
        Check(child.ExitCode != 0 && text.Contains("operation: host.unhandled\nSystem.InvalidOperationException",
            StringComparison.Ordinal) && !text.Contains("secret", StringComparison.Ordinal), "an unhandled exception");
    }

    // The real host beside this program. A test instance has pipes, a mutex and a log folder of its own.
    private static async Task ProcessAsync(CancellationToken ct)
    {
        var instance = Guid.NewGuid();
        var logs = Path.Combine(Path.GetTempPath(), "AL-log-tests", instance.ToString("N"));
        var manifest = Path.Combine(AppContext.BaseDirectory, "session.images");
        var previous = Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE");
        Environment.SetEnvironmentVariable("AL_SESSION_INSTANCE", instance.ToString());
        try
        {
            // Without the list of session images the host cannot start.
            File.Delete(manifest);
            Check(await HostExitAsync(ct) != 0, "the host fails");
            var text = Read(Path.Combine(logs, FailureLogLocation.SessionHost));
            Check(text.Contains("operation: host.main\nSystem.IO.FileNotFoundException", StringComparison.Ordinal),
                $"the failed start is recorded in {logs}");
            Directory.Delete(logs, recursive: true);

            File.WriteAllText(manifest, "");
            using var election = new Mutex(false, new Installation().Name);
            Check(await HostExitAsync(ct) == 0 && !Directory.Exists(logs), "the host that lost the election writes nothing");
        }
        finally
        {
            Environment.SetEnvironmentVariable("AL_SESSION_INSTANCE", previous);
            File.Delete(manifest);
        }
    }

    private static async Task<int> HostExitAsync(CancellationToken ct)
    {
        var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "AL.SessionHost.exe"))
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true
        };
        using var host = Process.Start(start)!;
        var error = host.StandardError.ReadToEndAsync(ct);
        try { await host.WaitForExitAsync(ct); }
        finally { if (!host.HasExited) host.Kill(); }
        await error;
        return host.ExitCode;
    }

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }

    private static string Read(string path)
    {
        if (!File.Exists(path)) return "";
        using var reader = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete));
        return reader.ReadToEnd();
    }

    // Holds the writer in its first entry.
    private sealed class HeldClock : TimeProvider, IDisposable
    {
        internal TaskCompletionSource Writing { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal ManualResetEventSlim Release { get; } = new();

        public override DateTimeOffset GetUtcNow()
        {
            Writing.TrySetResult();
            Release.Wait(CheckLimits.Hang * 2);
            return base.GetUtcNow();
        }

        public void Dispose() => Release.Dispose();
    }
}
