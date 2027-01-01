using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AL.Bench;

/// <summary>A bounded, headless workload on a fresh isolated session host.</summary>
internal static class LiveMeasurement
{
    internal static async Task RunAsync(string name, int host, CancellationToken ct)
    {
        if (!Guid.TryParse(Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE"), out var instance)
            || instance == Guid.Empty || host <= 0)
            throw new InvalidOperationException("Run the live probe through the isolated benchmark launcher.");
        int count = name switch
        {
            "idle-1" => 1,
            "idle-8" or "output-8" => 8,
            "idle-16" or "agents-16" => 16,
            "idle-32" or "focus-32" => 32,
            _ => throw new ArgumentOutOfRangeException(nameof(name))
        };
        var panes = new List<LivePane>();
        try
        {
            for (var i = 0; i < count; i++) panes.Add(await LivePane.OpenAsync(host, ct));
            await Task.WhenAll(panes.Select(pane => pane.SettleAsync(ct)));
            int[] shells = panes.Select(pane => pane.ShellProcessId).ToArray();
            var before = ProcessSample.Capture(host, shells);
            var start = Stopwatch.GetTimestamp();
            var samples = await Task.WhenAll(panes.Select((pane, i) => pane.SampleAsync(name, i, start, ct)));
            var elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            var after = ProcessSample.Capture(host, shells);
            var result = new LiveSample(name, elapsed, before, after, samples);
            Console.WriteLine(JsonSerializer.Serialize(result, LiveJson.Default.LiveSample));
        }
        finally
        {
            await Task.WhenAll(panes.Select(pane => pane.DisposeAsync().AsTask()));
        }
    }
}

internal sealed record ProcessSample(ProcessCounters Host, ProcessCounters Runner, ProcessCounters Shells,
    long RunnerAllocatedBytes)
{
    internal static ProcessSample Capture(int host, int[] shells) =>
        new(ProcessCounters.Sum([host]), ProcessCounters.Sum([Environment.ProcessId]), ProcessCounters.Sum(shells),
            GC.GetTotalAllocatedBytes());
}

internal sealed record ProcessCounters(double CpuMs, long PrivateBytes, int Handles, int Threads)
{
    internal static ProcessCounters Sum(int[] ids)
    {
        double cpu = 0;
        long bytes = 0;
        int handles = 0, threads = 0;
        foreach (var id in ids)
        {
            using var process = Process.GetProcessById(id);
            cpu += process.TotalProcessorTime.TotalMilliseconds;
            bytes += process.PrivateMemorySize64;
            handles += process.HandleCount;
            threads += process.Threads.Count;
        }
        return new(cpu, bytes, handles, threads);
    }
}

internal sealed record LiveSample(string Name, double ElapsedMs, ProcessSample Before, ProcessSample After,
    PaneSample[] Panes);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(LiveSample))]
internal sealed partial class LiveJson : JsonSerializerContext;
