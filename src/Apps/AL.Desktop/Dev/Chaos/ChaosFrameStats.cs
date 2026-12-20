using System.Globalization;

namespace AL.Desktop;

internal readonly record struct ChaosFrameSnapshot(int Frames, double AverageMs, double MaxMs, int Hitches)
{
    internal static ChaosFrameSnapshot Empty => default;

    internal string Format() => Frames == 0
        ? "no frames yet"
        : string.Create(CultureInfo.InvariantCulture,
            $"frame {AverageMs:0.0} avg · {MaxMs:0.0} max ms\nhitches >50 ms: {Hitches} / 5 s");
}

// Sliding window of UI frame times. A frame longer than the hitch limit counts as a UI thread stall.
internal sealed class ChaosFrameStats(TimeSpan? window = null, double hitchMs = 50)
{
    internal static readonly TimeSpan DefaultWindow = TimeSpan.FromSeconds(5);
    private readonly TimeSpan span = window ?? DefaultWindow;
    private readonly Queue<(TimeSpan At, double Ms)> frames = new();

    internal void AddFrame(TimeSpan at, double frameMs)
    {
        if (frameMs < 0 || double.IsNaN(frameMs)) return;
        frames.Enqueue((at, frameMs));
        Trim(at);
    }

    internal ChaosFrameSnapshot Snapshot(TimeSpan now)
    {
        Trim(now);
        if (frames.Count == 0) return ChaosFrameSnapshot.Empty;
        double sum = 0, max = 0;
        int hitches = 0;
        foreach (var (_, ms) in frames)
        {
            sum += ms;
            max = Math.Max(max, ms);
            if (ms > hitchMs) hitches++;
        }
        return new(frames.Count, sum / frames.Count, max, hitches);
    }

    internal void Clear() => frames.Clear();

    private void Trim(TimeSpan now)
    {
        while (frames.TryPeek(out var oldest) && now - oldest.At > span) frames.Dequeue();
    }
}
