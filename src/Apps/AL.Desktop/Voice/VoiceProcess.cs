namespace AL.Desktop;

internal readonly record struct VoicePreview(int Samples, string Text);

internal interface IVoiceSource : IDisposable
{
    string Backend => "CPU";
    Task<string> RecordAsync(Action listening, Action<int> level, Action<VoicePreview> preview,
        Action captured, Task stop, CancellationToken cancellation);
}

// Only a verified, idle worker can be returned to the next user gesture.
internal sealed class VoiceProcess : IVoiceSource
{
    internal static bool Installed { get; } = VoiceWorker.Installed(VoiceDevice.CPU);
    public string Backend { get; private set; } = "";
    private VoiceWorker? active;

    public void Dispose()
    {
        if (active is { } worker) VoiceWorker.Stop(worker.Process);
    }

    private async Task<bool> OpenAsync(AssistantVoiceOptions options, Task stop, CancellationToken token)
    {
        var worker = active = VoiceRuntime.Take(options);
        using var registration = token.Register(() => VoiceWorker.Stop(worker.Process));
        if (!await worker.ReadyAsync(stop, token)) return false;
        Backend = worker.Device == VoiceDevice.GPU ? "CUDA" :
            options.Device == VoiceDevice.GPU ? "CPU fallback" : "CPU";
        return true;
    }

    public async Task<string> RecordAsync(Action listening, Action<int> level, Action<VoicePreview> preview, Action captured, Task stop,
        CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        limit.CancelAfter(TimeSpan.FromSeconds(60));
        var token = limit.Token;
        var options = AssistantService.Shared.Voice;
        try
        {
            try
            {
                if (!await OpenAsync(options, stop, token)) return "";
            }
            catch (Exception e) when (active?.Device == VoiceDevice.GPU &&
                (e is IOException or System.ComponentModel.Win32Exception or InvalidOperationException))
            {
                token.ThrowIfCancellationRequested();
                VoiceRuntime.FailedGpu();
                if (options.Device == VoiceDevice.GPU && !options.Fallback) throw;
                active.Dispose();
                active = null;
                if (stop.IsCompleted || !await OpenAsync(options with { Device = VoiceDevice.CPU }, stop, token)) return "";
                Backend = "CPU fallback";
            }

            token.ThrowIfCancellationRequested();
            if (stop.IsCompleted) return "";
            var worker = active!;
            string? text;
            using (token.Register(() => VoiceWorker.Stop(worker.Process)))
                text = await CaptureAsync(worker, () =>
                {
                    VoiceRuntime.LastBackend = Backend;
                    listening();
                }, level, preview, captured, stop, token);
            token.ThrowIfCancellationRequested();
            if (text is null) return "";
            active = null;
            VoiceRuntime.Return(worker, options);
            return text;
        }
        finally
        {
            active?.Dispose();
            active = null;
        }
    }

    private static async Task<string?> CaptureAsync(VoiceWorker worker, Action listening, Action<int> level,
        Action<VoicePreview> preview, Action captured, Task stop, CancellationToken token)
    {
        // Never retry after R. A fallback must not start a second microphone session.
        var process = worker.Process;
        var output = process.StandardOutput;
        worker.Record();
        var started = output.ReadLineAsync(token).AsTask();
        if (await Task.WhenAny(stop, started) == stop) return null;
        if (await started != "LISTENING")
            throw new IOException("Check the default microphone and Windows microphone access.");
        listening();
        bool stopping = false, released = false;
        while (true)
        {
            var next = output.ReadLineAsync(token).AsTask();
            if (!stopping && await Task.WhenAny(stop, next) == stop)
            {
                stopping = true;
                // The helper may have just reached its time limit and closed the pipe.
                try
                {
                    process.StandardInput.BaseStream.WriteByte(1);
                    await process.StandardInput.BaseStream.FlushAsync(token);
                }
                catch (IOException) { }
            }
            var fields = (await next)?.Split(' ', 3);
            if (!released && fields is ["CAPTURED"])
            {
                released = stopping = true;
                captured();
                continue;
            }
            if (!released && fields is ["LEVEL", var raw] && int.TryParse(raw, out int percent) && percent is >= 0 and <= 100)
            {
                if (!stopping) level(percent);
                continue;
            }
            if (fields is not [var kind, var length, var text] || !int.TryParse(length, out int samples) ||
                samples is < 0 or > 480000 || kind != (released ? "FINAL" : "PART"))
                throw new IOException("Recording was interrupted. Check the microphone.");
            if (kind == "FINAL") return text.Trim();
            if (!stopping) preview(new(samples, text.Trim()));
        }
    }
}
