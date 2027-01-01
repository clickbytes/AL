using System.Runtime.ExceptionServices;

namespace AL.Desktop;

internal readonly record struct VoicePreview(int Samples, string Text);

internal interface IVoiceSource : IDisposable
{
    string Backend => "CPU";
    /// <summary>What the person has to know about the text of the last recording, such as that it ended early.</summary>
    string? Notice => null;
    Task<string> RecordAsync(Action listening, Action<int> level, Action<VoicePreview> preview,
        Action captured, Task stop, CancellationToken cancellation);
}

/// <summary>The key was released before the microphone could listen. The model keeps loading.</summary>
internal sealed class VoiceLoadingException()
    : IOException("The speech model is still loading. Hold the key again in a moment.");

// Only a verified, idle worker can be returned to the next user gesture.
internal sealed class VoiceProcess(VoiceRuntime runtime) : IVoiceSource
{
    internal const string EndedEarly = "The recording ended early. Check the text.";
    internal static bool Installed { get; } = VoiceWorker.Installed(VoiceDevice.CPU);
    public string Backend { get; private set; } = "";
    public string? Notice { get; private set; }
    internal VoiceSamples Samples { get; } = new();
    private IVoiceWorker? active;

    public void Dispose() => active?.Stop();

    public async Task<string> RecordAsync(Action listening, Action<int> level, Action<VoicePreview> preview,
        Action captured, Task stop, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        Notice = null;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        limit.CancelAfter(TimeSpan.FromSeconds(60));
        var token = limit.Token;
        var options = runtime.Options;
        try
        {
            bool ready;
            try { ready = await OpenAsync(options, stop, token); }
            catch (Exception e) when (active?.Device == VoiceDevice.GPU && Failed(e))
            {
                token.ThrowIfCancellationRequested();
                runtime.FailedStart();
                if (!VoiceDevices.MayUseCpu(options)) throw;
                Discard();
                ready = await OpenAsync(options with { Device = VoiceDevice.CPU }, stop, token);
                Backend = "CPU fallback";
            }

            token.ThrowIfCancellationRequested();
            if (!ready || stop.IsCompleted) throw Loading(options);
            var worker = active!;
            var capture = new VoiceCapture(worker, Samples, new(() =>
            {
                runtime.LastBackend = Backend;
                listening();
            }, level, preview, captured, runtime.FailedRecording));
            string? text;
            try
            {
                using (token.Register(worker.Stop)) text = await capture.RunAsync(stop, token);
            }
            // Only the pipe: an error of a callback is not a failure of the worker.
            catch (Exception failure) when (failure is IOException or ObjectDisposedException &&
                !token.IsCancellationRequested)
            {
                return await RecoverAsync(failure, capture, options, captured, cancellation);
            }
            token.ThrowIfCancellationRequested();
            if (text is null) throw Loading(options);
            if (capture.FellBack) OnTheCpu("CPU fallback");
            else
            {
                active = null;
                runtime.Return(worker, options);
            }
            return text;
        }
        catch (Exception e) when (Failed(e) && token.IsCancellationRequested)
        {
            // The end of a killed worker is the cancellation that killed it, not a failure.
            throw new OperationCanceledException(token);
        }
        finally
        {
            Discard();
            Samples.Clear();
        }
    }

    private static bool Failed(Exception e) =>
        e is IOException or System.ComponentModel.Win32Exception or InvalidOperationException;

    /// <returns>Whether the worker may record. False when the user's Stop came first.</returns>
    private async Task<bool> OpenAsync(AssistantVoiceOptions options, Task stop, CancellationToken token)
    {
        var worker = active = runtime.Take(options);
        using var registration = token.Register(worker.Stop);
        bool ready;
        try { ready = await worker.Protocol.ReadyAsync(VoiceWorker.Provider(worker.Device), stop, token); }
        catch (IOException) { throw new IOException($"Could not prepare the {worker.Device} speech model."); }
        Backend = worker.Device == VoiceDevice.GPU ? "CUDA" :
            options.Device == VoiceDevice.GPU ? "CPU fallback" : "CPU";
        return ready;
    }

    // The worker goes on loading, so that the next press finds it ready.
    private VoiceLoadingException Loading(AssistantVoiceOptions options)
    {
        if (active is { } worker) runtime.Keep(worker, options);
        active = null;
        return new();
    }

    /// <summary>The worker failed while recording. What it had sent is recognized on the CPU.</summary>
    private async Task<string> RecoverAsync(Exception failure, VoiceCapture capture, AssistantVoiceOptions options,
        Action captured, CancellationToken cancellation)
    {
        var gpu = active!.Device == VoiceDevice.GPU;
        Discard();
        if (gpu && !capture.MicrophoneLost) runtime.FailedRecording();
        if (Samples.Length == 0 || !VoiceDevices.MayUseCpu(options)) ExceptionDispatchInfo.Throw(failure);
        // The microphone closed with its process.
        if (!capture.Captured) captured();
        // The time of the failed recording does not count against its replay.
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        limit.CancelAfter(TimeSpan.FromSeconds(60));
        string text = "";
        try
        {
            var worker = active = runtime.Replay();
            text = await VoiceReplay.RunAsync(worker, Samples.Audio, limit.Token);
        }
        catch (Exception e) when (Failed(e) && !limit.IsCancellationRequested) { ExceptionDispatchInfo.Throw(failure); }
        OnTheCpu(gpu ? "CPU fallback" : "CPU");
        if (!capture.Captured) Notice = EndedEarly;
        return text;
    }

    private void OnTheCpu(string backend) => runtime.LastBackend = Backend = backend;

    private void Discard()
    {
        active?.Dispose();
        active = null;
    }
}
