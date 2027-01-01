using System.Buffers.Binary;
using System.Runtime.InteropServices;
using AL.Desktop;

internal static class AssistantVoiceCueChecks
{
    internal static void Run()
    {
        foreach (var cue in Enum.GetValues<AssistantCue>()) CheckWave(cue);
        var calls = 0;
        void Unavailable(byte[] _)
        {
            calls++;
            throw new DllNotFoundException("Simulated missing audio driver");
        }
        var pending = new List<Action>();
        AssistantVoiceCues.Schedule(AssistantCue.Listening, 25, Unavailable, pending.Add);
        AssistantVoiceCues.Schedule(AssistantCue.Captured, 25, Unavailable, pending.Add);
        Check(calls == 0 && pending.Count == 2, "playback defers to the worker");
        pending[0]();
        Check(calls == 0, "capture ended before delayed listening cue");
        AssistantVoiceCues.Schedule(AssistantCue.Answer, 0, Unavailable, pending.Add);
        pending[1]();
        Check(calls == 0 && pending.Count == 2, "mute also invalidates queued playback");
        AssistantVoiceCues.Schedule(AssistantCue.Error, 25, Unavailable, play => play());
        Check(calls == 1, "an unavailable audio library does not fail the request");
        Console.WriteLine("PASS Ask AL voice cue format, pitch, fades, peak, volume, mute, stale cues and missing audio library");
    }

    private static void CheckWave(AssistantCue cue)
    {
        var wave = AssistantCueWave.Render(cue, 100);
        int Value(int offset) => BinaryPrimitives.ReadInt32LittleEndian(wave.AsSpan(offset));
        Check(wave.AsSpan(0, 4).SequenceEqual("RIFF"u8) && Value(4) == wave.Length - 8 &&
            wave.AsSpan(8, 8).SequenceEqual("WAVEfmt "u8) && Value(16) == 16 &&
            Value(20) == 0x00010001 && Value(24) == 24000 && Value(28) == 48000 && Value(32) == 0x00100002 &&
            wave.AsSpan(36, 4).SequenceEqual("data"u8) && Value(40) == wave.Length - 44, $"{cue} PCM header");
        var samples = Samples(wave);
        var quiet = Samples(AssistantCueWave.Render(cue, 25));
        Check(samples.Length is >= 1920 and <= 3600 && samples[0] == 0 && samples[^1] == 0, $"{cue} duration and ends");
        Check(wave.AsSpan().SequenceEqual(AssistantCueWave.Render(cue, 150)), $"{cue} volume ceiling");
        var peak = 0;
        var edgePeak = 0;
        var maxGainError = 0;
        for (var i = 0; i < samples.Length; i++)
        {
            var amplitude = Math.Abs((int)samples[i]);
            peak = Math.Max(peak, amplitude);
            maxGainError = Math.Max(maxGainError, Math.Abs(samples[i] - 4 * quiet[i]));
            if (i < 48 || i >= samples.Length - 48) edgePeak = Math.Max(edgePeak, amplitude);
        }
        Check(maxGainError <= 2, $"{cue} gain");
        Check(edgePeak < 50, $"{cue} smooth edges");
        Check(peak is > 8000 and <= 8192, $"{cue} peak");
        var first = Crossings(samples[..(samples.Length / 2)]);
        var last = Crossings(samples[(samples.Length / 2)..]);
        Check(cue switch
        {
            AssistantCue.Listening => last > first + 8,
            AssistantCue.Captured => first > last + 8,
            AssistantCue.Answer => last > first && first > 60,
            AssistantCue.Error => first > last && first < 30,
            _ => false
        }, $"{cue} distinct pitch contour");
    }

    private static ReadOnlySpan<short> Samples(byte[] wave) => MemoryMarshal.Cast<byte, short>(wave.AsSpan(44));

    private static int Crossings(ReadOnlySpan<short> samples)
    {
        var count = 0;
        for (var i = 1; i < samples.Length; i++)
            if (samples[i - 1] <= 0 && samples[i] > 0) count++;
        return count;
    }

    private static void Check(bool success, string stage)
    {
        if (!success) throw new InvalidOperationException($"Assistant voice cue failed at {stage}.");
    }
}
