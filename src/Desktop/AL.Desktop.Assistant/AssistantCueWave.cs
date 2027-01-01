namespace AL.Desktop;

/// <summary>Short, smoothly windowed frequency sweeps in mono 16-bit PCM.</summary>
internal static class AssistantCueWave
{
    private const int Rate = 24000;

    internal static byte[] Render(AssistantCue cue, int volume)
    {
        var (milliseconds, startHz, endHz) = cue switch
        {
            AssistantCue.Listening => (85, 490, 1120),
            AssistantCue.Captured => (95, 1000, 460),
            AssistantCue.Answer => (135, 1050, 1190),
            AssistantCue.Error => (150, 405, 220),
            _ => throw new ArgumentOutOfRangeException(nameof(cue))
        };
        var samples = Rate * milliseconds / 1000;
        var wave = new byte[44 + samples * sizeof(short)];
        using var writer = new BinaryWriter(new MemoryStream(wave));
        writer.Write("RIFF"u8);
        writer.Write(wave.Length - 8);
        writer.Write("WAVEfmt "u8);
        writer.Write(16);
        writer.Write((ushort)1); // PCM
        writer.Write((ushort)1); // mono
        writer.Write(Rate);
        writer.Write(Rate * sizeof(short));
        writer.Write((ushort)sizeof(short));
        writer.Write((ushort)16);
        writer.Write("data"u8);
        writer.Write(samples * sizeof(short));

        // Scale the samples locally. Even at full setting, reserve 12 dB of headroom.
        var peak = short.MaxValue * 0.25 * Math.Clamp(volume, 0, 100) / 100;
        for (var i = 0; i < samples; i++)
        {
            var t = i / (samples - 1.0);
            var envelope = Math.Sin(Math.PI * t);
            var phase = Math.Tau * i / Rate * (startHz + (endHz - startHz) * t / 2);
            writer.Write((short)Math.Round(peak * envelope * envelope * Math.Sin(phase)));
        }
        return wave;
    }
}
