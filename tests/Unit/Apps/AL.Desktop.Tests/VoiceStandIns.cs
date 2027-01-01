using System.IO.Pipelines;
using System.Text;
using AL.Desktop;

/// <summary>A worker that the check scripts: it says lines and hears what AL writes, both through memory.</summary>
internal sealed class ScriptedWorker : IVoiceWorker
{
    private readonly Pipe events = new(new PipeOptions(pauseWriterThreshold: 0));
    private readonly Pipe commands = new(new PipeOptions(pauseWriterThreshold: 0));
    private readonly Stream heard;
    private bool ended;

    internal ScriptedWorker(VoiceDevice device)
    {
        Device = device;
        heard = commands.Reader.AsStream();
        Protocol = new(commands.Writer.AsStream(), events.Reader.AsStream());
    }

    public VoiceDevice Device { get; }
    public VoiceProtocol Protocol { get; }
    public bool Exited { get; private set; }
    internal bool Stopped { get; private set; }
    internal bool Disposed { get; private set; }

    internal void Say(params string[] lines)
    {
        if (ended) return;
        var text = Encoding.UTF8.GetBytes(string.Concat(lines.Select(line => line + "\r\n")));
        events.Writer.WriteAsync(text).AsTask().GetAwaiter().GetResult();
    }

    /// <summary>The process ends: AL reads what it said and then the end of the stream.</summary>
    internal void Die()
    {
        Exited = true;
        if (ended) return;
        ended = true;
        events.Writer.Complete();
    }

    internal static string Pcm(byte[] audio) => "PCM " + Convert.ToBase64String(audio);

    internal async Task HearAsync(int command)
    {
        var buffer = new byte[1];
        await heard.ReadExactlyAsync(buffer).AsTask().WaitAsync(VoiceRig.Patience);
        if (buffer[0] != command) throw new InvalidOperationException($"The worker heard {buffer[0]}, not {command}.");
    }

    /// <summary>Everything up to the end of the input, which a replay closes.</summary>
    internal async Task<byte[]> HearRestAsync()
    {
        using var rest = new MemoryStream();
        await heard.CopyToAsync(rest).WaitAsync(VoiceRig.Patience);
        return rest.ToArray();
    }

    public void Stop()
    {
        Stopped = true;
        Die();
    }

    public void Dispose()
    {
        Disposed = true;
        Die();
    }
}

/// <summary>A measurement that prefers the GPU and happens when the check says so.</summary>
internal sealed class ScriptedBenchmark : IVoiceBenchmark
{
    public bool Installed => true;
    public VoiceTimings? Cached => new(125000, 22000);
    public bool Busy => false;
    public event Action? Starting;
    public event Action? Measured;
    internal void Start() => Starting?.Invoke();
    internal void Succeed() => Measured?.Invoke();
    public Task<VoiceResult> RunAsync() => Task.FromResult<VoiceResult>(default);
}

/// <summary>A runtime with scripted workers, its own clock and no hardware.</summary>
internal sealed class VoiceRig : IDisposable
{
    internal static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);
    private readonly Queue<ScriptedWorker> waiting = new();

    internal VoiceRig(AssistantVoiceOptions options)
    {
        Settings.Voice = options;
        Runtime = new(Settings, Benchmark, () => Now, () => new("Test", 8000, 12000), launch =>
        {
            Launches.Add(launch);
            var worker = waiting.Dequeue();
            return worker.Device == launch.Device ? worker :
                throw new InvalidOperationException($"AL started a {launch.Device} worker.");
        }, _ => { });
    }

    internal static VoiceRig Cpu() => new(new() { Device = VoiceDevice.CPU });
    internal static VoiceRig Auto() => new(new());
    internal AskMemory Settings { get; } = new();
    internal ScriptedBenchmark Benchmark { get; } = new();
    internal List<VoiceLaunch> Launches { get; } = [];
    internal VoiceRuntime Runtime { get; }
    internal long Now { get; set; }

    /// <summary>The worker that the next start gets.</summary>
    internal ScriptedWorker Expect(VoiceDevice device)
    {
        var worker = new ScriptedWorker(device);
        waiting.Enqueue(worker);
        return worker;
    }

    internal VoiceTake Record() => new(Runtime);

    public void Dispose() => Runtime.Dispose();
}

/// <summary>One recording through the source of the desktop, with all that it reported.</summary>
internal sealed class VoiceTake
{
    private readonly TaskCompletionSource stop = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource listening = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource previewed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly CancellationTokenSource cancel = new();

    internal VoiceTake(VoiceRuntime runtime)
    {
        Source = new(runtime);
        Text = Source.RecordAsync(() =>
        {
            Listened++;
            listening.TrySetResult();
        }, Levels.Add, preview =>
        {
            Previews.Add(preview);
            previewed.TrySetResult();
        }, () => Captured++, stop.Task, cancel.Token);
    }

    internal VoiceProcess Source { get; }
    internal Task<string> Text { get; }
    internal int Listened { get; private set; }
    internal int Captured { get; private set; }
    internal List<int> Levels { get; } = [];
    internal List<VoicePreview> Previews { get; } = [];

    internal void Stop() => stop.TrySetResult();
    internal void Cancel() => cancel.Cancel();
    internal Task ListeningAsync() => listening.Task.WaitAsync(VoiceRig.Patience);
    internal Task PreviewedAsync() => previewed.Task.WaitAsync(VoiceRig.Patience);
    internal Task<string> FinishAsync() => Text.WaitAsync(VoiceRig.Patience);

    /// <returns>What the recording failed with.</returns>
    internal async Task<Exception> FailAsync()
    {
        try { await FinishAsync(); }
        catch (Exception e) when (e is IOException or OperationCanceledException) { return e; }
        throw new InvalidOperationException("The recording did not fail.");
    }
}
