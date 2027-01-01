namespace AL.Desktop;

/// <summary>One hands-free recording. Measure pauses in captured audio, independent of UI and decoder latency.</summary>
internal sealed class AssistantEndpoint(int silenceMs)
{
    // tools/Voice/level.h reports one RMS reading per 1,280 samples at 16 kHz.
    // A meter unit spans 0.6 dB, with 0 at or below -60 dBFS.
    private const int FrameMs = 80;
    private readonly int timeout = Math.Clamp(silenceMs, 800, 3000);
    private double floor = -1;
    private int activeFrames;
    private int quietMs;
    private bool finished;

    internal bool HeardSpeech { get; private set; }

    // A short or soft word can evade the meter. Cumulative previews can repeat while the user is silent.
    internal void ObserveTranscript() => HeardSpeech = true;

    internal bool Push(int level)
    {
        if (finished || level is < 0 or > 100) return false;

        // A muted input can produce zeros before the actual room noise arrives.
        // Cap the first estimate near -41 dBFS in case the user speaks immediately.
        if (floor < 0 && level > 0) floor = Math.Min(level, 32);
        var threshold = HeardSpeech ? Math.Max(12, floor + 7) : Math.Max(18, floor + 12);
        if (level >= threshold)
        {
            activeFrames++;
            if (activeFrames >= 3) HeardSpeech = true;
            // A single click during a pause should neither advance nor erase the pause.
            if (activeFrames >= 2) quietMs = 0;
            return false;
        }

        // Track the background only in quieter frames. Follow drops faster than rises.
        if (level > 0) floor += (level - floor) * (level < floor ? 0.35 : 0.08);
        activeFrames = 0;
        if (!HeardSpeech) return false;
        quietMs += FrameMs;
        finished = quietMs >= timeout;
        return finished;
    }
}
