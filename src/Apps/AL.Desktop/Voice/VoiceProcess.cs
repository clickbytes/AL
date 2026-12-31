using System.Diagnostics;
using System.Text;

namespace AL.Desktop;

internal readonly record struct VoicePreview(int Samples, string Text);

internal interface IVoiceSource : IDisposable
{
    Task<string> RecordAsync(Action listening, Action<int> level, Action<VoicePreview> preview,
        Task stop, CancellationToken cancellation);
}

// This optional first-party helper loads one CPU model per recording. No audio crosses the desktop pipe.
internal sealed class VoiceProcess : IVoiceSource
{
    private static readonly string DirectoryPath = Path.Combine(AppContext.BaseDirectory, "Voice");
    private static readonly string Executable = Path.Combine(DirectoryPath, "al-voice.exe");

    internal static bool Installed { get; } = OperatingSystem.IsWindows() && File.Exists(Executable) &&
        File.Exists(Path.Combine(DirectoryPath, "sherpa-onnx-c-api.dll")) &&
        File.Exists(Path.Combine(DirectoryPath, "onnxruntime.dll")) &&
        new[] { "encoder.int8.onnx", "decoder.int8.onnx", "joiner.int8.onnx", "tokens.txt" }
            .All(name => File.Exists(Path.Combine(DirectoryPath, "parakeet", name)));

    private Process? prepared = Start();

    private static Process Start()
    {
        var start = new ProcessStartInfo(Executable)
        {
            WorkingDirectory = DirectoryPath, CreateNoWindow = true, UseShellExecute = false,
            RedirectStandardInput = true, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8,
            StandardInputEncoding = new UTF8Encoding(false),
            ArgumentList = { "--mic", "parakeet", Math.Clamp(Environment.ProcessorCount / 2, 1, 6).ToString() }
        };
        return Process.Start(start) ?? throw new IOException("Cannot start voice recognition.");
    }

    public void Dispose()
    {
        if (prepared is null) return;
        using var process = prepared;
        prepared = null;
        Stop(process);
    }

    private static void Stop(Process process)
    {
        if (process.HasExited) return;
        try { process.Kill(); }
        catch (InvalidOperationException) { }
        catch (System.ComponentModel.Win32Exception) when (process.HasExited) { }
    }

    public async Task<string> RecordAsync(Action listening, Action<int> level, Action<VoicePreview> preview, Task stop,
        CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        limit.CancelAfter(TimeSpan.FromSeconds(50));
        var token = limit.Token;
        using var process = prepared ?? Start();
        prepared = null;
        // A pipe read can remain pending while the native decoder is computing.
        // Terminate on cancellation even when no further preview is available.
        using var registration = token.Register(() => Stop(process));
        try
        {
            var output = process.StandardOutput;
            var armed = output.ReadLineAsync(token).AsTask();
            if (await Task.WhenAny(stop, armed) == stop) return "";
            if (await armed != "ARMED")
                throw new IOException("Could not load the local voice model.");
            if (stop.IsCompleted || token.IsCancellationRequested) return "";
            process.StandardInput.BaseStream.WriteByte((byte)'R');
            await process.StandardInput.BaseStream.FlushAsync(token);
            var started = output.ReadLineAsync(token).AsTask();
            if (await Task.WhenAny(stop, started) == stop) return "";
            if (await started != "LISTENING")
                throw new IOException("Check the default microphone and Windows microphone access.");
            listening();
            bool stopping = false;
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
                if (fields is ["LEVEL", var raw] && int.TryParse(raw, out int percent) && percent is >= 0 and <= 100)
                {
                    if (!stopping) level(percent);
                    continue;
                }
                if (fields is not [var kind, var length, var text] || !int.TryParse(length, out int samples) ||
                    samples is < 0 or > 480000 || kind is not ("PART" or "FINAL"))
                    throw new IOException("Recording was interrupted. Check the microphone.");
                if (kind == "FINAL")
                {
                    await process.WaitForExitAsync(token);
                    if (process.ExitCode != 0) throw new IOException("Recognition failed.");
                    return text.Trim();
                }
                if (!stopping) preview(new(samples, text.Trim()));
            }
        }
        finally
        {
            Stop(process);
            await process.WaitForExitAsync();
        }
    }
}
