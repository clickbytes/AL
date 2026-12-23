using System.Text;

namespace AL.Desktop;

/// <summary>
/// The mouse reports on their way to the program, one write at a time. Presses, releases and the wheel all arrive in
/// order. Of the movements only the latest one waits, so that they cannot queue up behind a slow program.
/// </summary>
internal sealed class MouseOutbox(Func<string, Task> send)
{
    // Stays below what the host accepts in one write.
    private const int WriteSize = 8192;
    private readonly Queue<string> reports = new();
    private string? motion;
    private bool sending;
    private bool held;

    internal void Report(string report)
    {
        Add(report);
        _ = PumpAsync();
    }

    /// <summary>Waits for the next write or for Take.</summary>
    internal void Add(string report)
    {
        motion = null;
        reports.Enqueue(report);
    }

    internal void Move(string report)
    {
        if (held) return;
        motion = report;
        _ = PumpAsync();
    }

    /// <summary>Nothing is written while something else must not be interrupted.</summary>
    internal void Hold()
    {
        held = true;
        motion = null;
    }

    internal void Resume()
    {
        held = false;
        _ = PumpAsync();
    }

    /// <summary>The reports that must be written before text that is typed now. A waiting movement is outdated.</summary>
    internal string? Take()
    {
        motion = null;
        if (reports.Count == 0) return null;
        var taken = new StringBuilder();
        while (reports.TryDequeue(out var report)) taken.Append(report);
        return taken.ToString();
    }

    /// <summary>Forgets what belonged to another terminal.</summary>
    internal void Clear()
    {
        reports.Clear();
        motion = null;
        held = false;
    }

    private async Task PumpAsync()
    {
        if (sending) return;
        sending = true;
        try
        {
            while (!held && Next() is { } text) await send(text);
        }
        catch (Exception)
        {
            // The connection reports its own failure. A report that failed is not repeated.
            Clear();
        }
        finally
        {
            sending = false;
        }
    }

    private string? Next()
    {
        if (reports.Count == 0)
        {
            var latest = motion;
            motion = null;
            return latest;
        }
        var next = new StringBuilder(reports.Dequeue());
        while (reports.TryPeek(out var report) && next.Length + report.Length <= WriteSize)
            next.Append(reports.Dequeue());
        return next.ToString();
    }
}
