using AL.Desktop;
using Avalonia.Threading;
using System.Diagnostics;

internal static class VoiceBackendChecks
{
    // Explicit, local hardware check. The worker must stay ARMED. No microphone command is sent.
    internal static void Run()
    {
        const string key = "AL_SESSION_INSTANCE";
        var old = Environment.GetEnvironmentVariable(key);
        var instance = Guid.NewGuid();
        Environment.SetEnvironmentVariable(key, instance.ToString("D"));
        var dir = AssistantOptions.Root;
        try
        {
            if (!VoiceProcess.Installed) throw new InvalidOperationException("The CPU package is missing.");
            var start = VoiceHardware.Read();
            var benchmark = TestApplication.Services.Voice.Benchmark;
            var runtime = TestApplication.Services.Voice.Runtime;
            var pending = benchmark.RunAsync();
            if (pending != benchmark.RunAsync()) throw new InvalidOperationException("Parallel benchmarks");
            var measurement = Wait(pending);
            Console.WriteLine(measurement.Description);
            var (cpu, gpu) = measurement.Timings;
            if (cpu <= 0 || (benchmark.Installed && gpu <= 0)) throw new InvalidOperationException("Benchmark failed");
            var options = TestApplication.Services.Assistant.Voice;
            var expected = measurement.Timings.PreferGpu ? VoiceDevice.GPU : VoiceDevice.CPU;
            runtime.Prepare();
            var first = (VoiceWorker)runtime.Take(options);
            var noStop = new TaskCompletionSource();
            using var timeout = new CancellationTokenSource(CheckLimits.Hang);
            try
            {
                var ready = first.Protocol.ReadyAsync(VoiceWorker.Provider(first.Device), noStop.Task, timeout.Token);
                if (first.Device != expected || !Wait(ready))
                    throw new InvalidOperationException("Incorrect automatic device");
                Console.WriteLine($"{expected} ready · {start?.Name} · free MiB before {start?.FreeMiB}, now {VoiceHardware.Read()?.FreeMiB}");
                runtime.Return(first, options);
            }
            catch { first.Dispose(); throw; }
            var second = (VoiceWorker)runtime.Take(options);
            if (!ReferenceEquals(first, second) || second.Process.HasExited)
            {
                second.Dispose();
                throw new InvalidOperationException("Worker was not reused");
            }
            using var idle = Process.GetProcessById(second.Process.Id);
            runtime.Return(second, options);
            var began = Stopwatch.StartNew();
            Until(() => idle.HasExited);
            if (began.Elapsed.TotalSeconds < options.IdleSeconds - 1) throw new InvalidOperationException("Premature eviction");
            Console.WriteLine($"PASS device benchmark, standby, reuse and idle eviction in {began.Elapsed.TotalSeconds:F1} s");
            // The audio that a failed worker had sent: a second of silence through a real CPU replay.
            using var replay = runtime.Replay();
            using var limit = new CancellationTokenSource(CheckLimits.Hang);
            if (Wait(VoiceReplay.RunAsync(replay, new byte[32000], limit.Token)) != "")
                throw new InvalidOperationException("Silence was recognized as words");
            Console.WriteLine("PASS replay of kept audio through a real worker, no microphone");
        }
        catch
        {
            Console.Error.WriteLine($"STT test data retained at {dir}");
            throw;
        }
        finally
        {
            TestApplication.Services.Voice.Runtime.Clear();
            Environment.SetEnvironmentVariable(key, old);
        }
        if (Path.GetFileName(dir) == instance.ToString("N") && Directory.Exists(dir)) Directory.Delete(dir, true);
    }

    private static T Wait<T>(Task<T> task)
    {
        Until(() => task.IsCompleted);
        return task.GetAwaiter().GetResult();
    }

    private static void Until(Func<bool> done)
    {
        var time = Stopwatch.StartNew();
        while (!done())
        {
            if (time.Elapsed > CheckLimits.Hang * 2) throw new TimeoutException("STT worker timed out");
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(10);
        }
    }
}
