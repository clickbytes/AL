using System.Text;
using System.Threading.Channels;

namespace AL.Desktop;

internal enum VoiceMessage
{
    Armed, Listening, Level, Samples, Part, Captured, Final, Fallback, CaptureLost, Benchmark
}

/// <summary>One line of al-voice. Value is the level, the number of samples or the measured microseconds.</summary>
internal readonly record struct VoiceLine(VoiceMessage Kind, long Value = 0, string Text = "", byte[]? Samples = null);

/// <summary>The line protocol with al-voice over its two streams. A line that nobody waited out stays pending, so a
/// worker can be left loading and taken up again. No error repeats a line: a line can hold audio or words.</summary>
internal sealed class VoiceProtocol(Stream commands, Stream events)
{
    private readonly Channel<VoiceLine> lines = Channel.CreateUnbounded<VoiceLine>();
    private Task? reading;
    private Task<VoiceLine>? next;
    private bool armed, abandoned;

    internal static IOException Interrupted() => new("Recording was interrupted. Check the microphone.");

    /// <summary>The next line, null at the end of the stream.</summary>
    internal async Task<VoiceLine?> TakeAsync(CancellationToken token)
    {
        VoiceLine line;
        try { line = await Next().WaitAsync(token); }
        catch (ChannelClosedException end)
        {
            token.ThrowIfCancellationRequested();
            return end.InnerException is null ? null : throw Interrupted();
        }
        // A cancelled recording must not look like a failed worker.
        token.ThrowIfCancellationRequested();
        next = null;
        return line;
    }

    /// <returns>False when stop came before the next line did.</returns>
    internal async Task<bool> ArrivesBeforeAsync(Task stop, CancellationToken token) =>
        await Task.WhenAny(stop, Next().WaitAsync(token)) != stop;

    /// <summary>Waits until the worker may record.</summary>
    /// <returns>False when the user's Stop came first. The line stays pending and the worker goes on loading.</returns>
    internal async Task<bool> ReadyAsync(string provider, Task stop, CancellationToken token)
    {
        while (!armed)
        {
            if (!await ArrivesBeforeAsync(stop, token)) return false;
            var line = await TakeAsync(token);
            if (line is { Kind: VoiceMessage.Armed } ready && ready.Text == provider) (armed, abandoned) = (true, false);
            // The rest of a recording that was given up is of no use to anyone.
            else if (!abandoned || line is not { } left || !Discard(left))
                throw new IOException("The speech worker is not ready.");
        }
        return !stop.IsCompleted && !token.IsCancellationRequested;
    }

    /// <summary>Opens the microphone, or starts to read the audio of a replay.</summary>
    internal void Record()
    {
        if (!armed) throw new InvalidOperationException("Voice worker is still loading.");
        armed = false;
        commands.WriteByte((byte)'R');
        commands.Flush();
    }

    /// <summary>Releases the microphone.</summary>
    internal void Stop()
    {
        commands.WriteByte(1);
        commands.Flush();
    }

    /// <summary>The recording is over before it began. The worker ends it on its own and is armed again.</summary>
    internal void Abandon()
    {
        abandoned = true;
        try { Stop(); }
        catch (IOException) { }
    }

    /// <summary>The audio that a replay recognizes in place of a microphone. It is the whole input.</summary>
    internal async Task SendAsync(ReadOnlyMemory<byte> audio, CancellationToken token)
    {
        await commands.WriteAsync(audio, token);
        await commands.FlushAsync(token);
        commands.Close();
    }

    private Task<VoiceLine> Next()
    {
        reading ??= Task.Run(ReadAsync);
        return next ??= lines.Reader.ReadAsync().AsTask();
    }

    // Away from the window's thread and ahead of it. A window that is busy for a moment must not fill the pipe:
    // the worker would wait to write and lose what the microphone records meanwhile.
    private async Task ReadAsync()
    {
        try
        {
            var reader = new StreamReader(events, new UTF8Encoding(false));
            while (await reader.ReadLineAsync() is { } line) lines.Writer.TryWrite(Parse(line));
            lines.Writer.Complete();
        }
        // Every failure goes to whoever waits for a line. A reader that ends without a word would leave it waiting.
        catch (Exception e) { lines.Writer.Complete(e); }
    }

    private static bool Discard(VoiceLine line)
    {
        if (line.Samples is { } audio) Array.Clear(audio);
        return line.Kind is VoiceMessage.Listening or VoiceMessage.Level or VoiceMessage.Samples or
            VoiceMessage.Part or VoiceMessage.Captured or VoiceMessage.Final;
    }

    private static VoiceLine Parse(string line)
    {
        var fields = line.Split(' ', 3);
        return fields switch
        {
            ["ARMED", var provider] => new(VoiceMessage.Armed, Text: provider),
            ["LISTENING"] => new(VoiceMessage.Listening),
            ["LEVEL", var raw] when Number(raw, 0, 100) is { } level => new(VoiceMessage.Level, level),
            ["PCM", var audio] => new(VoiceMessage.Samples, Samples: Decode(audio)),
            ["CAPTURED"] => new(VoiceMessage.Captured),
            ["PART" or "FINAL", var raw, var words] when Number(raw, 0, 480000) is { } samples =>
                new(fields[0] == "PART" ? VoiceMessage.Part : VoiceMessage.Final, samples, words.Trim()),
            ["FALLBACK", "cpu"] => new(VoiceMessage.Fallback),
            ["ERROR", "capture"] => new(VoiceMessage.CaptureLost),
            ["BENCH", var provider, var raw] when Number(raw, 1, 59_999_999) is { } microseconds =>
                new(VoiceMessage.Benchmark, microseconds, provider),
            _ => throw Interrupted()
        };
    }

    private static long? Number(string raw, long min, long max) =>
        long.TryParse(raw, out var value) && value >= min && value <= max ? value : null;

    private static byte[] Decode(string audio)
    {
        try
        {
            var pcm = Convert.FromBase64String(audio);
            if (pcm.Length % 2 == 0) return pcm;
        }
        catch (FormatException) { }
        throw Interrupted();
    }
}
