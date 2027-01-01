using System.Globalization;
using AL.Session.Contracts;
using Avalonia.Threading;

namespace AL.Desktop;

internal sealed class PaneFeedback
{
    private readonly DispatcherTimer timer = new();
    private string? notice;
    private string? context;
    private long revision;

    internal PaneFeedback() => timer.Tick += (_, _) => ClearNotice();

    internal event Action? Changed;
    private IDisposable? historyRead;
    private bool reading;
    internal string? Text => notice ?? (reading ? "READING EARLIER OUTPUT…" : context);

    internal void StopReadingHistory() => historyRead?.Dispose();

    internal IDisposable ReadingHistory()
    {
        StopReadingHistory();
        var delay = DispatcherTimer.RunOnce(() =>
        {
            reading = true;
            Changed?.Invoke();
        }, TimeSpan.FromMilliseconds(180));
        return historyRead = new HistoryRead(() =>
        {
            delay.Dispose();
            historyRead = null;
            if (!reading) return;
            reading = false;
            Changed?.Invoke();
        });
    }

    private sealed class HistoryRead(Action stop) : IDisposable
    {
        private Action? clear = stop;
        public void Dispose() => Interlocked.Exchange(ref clear, null)?.Invoke();
    }
    internal long Begin() => ++revision;

    internal void TextSizeChanged(int size, bool inherited) =>
        Complete(Begin(), inherited ? $"Text size · {size} · Default" : $"Text size · {size}");

    internal void Reset()
    {
        revision++;
        StopReadingHistory();
        context = null;
        ClearNotice();
    }

    private void ClearNotice()
    {
        timer.Stop();
        notice = null;
        Changed?.Invoke();
    }

    internal void Pasted(long operation, string clean, bool acknowledged) =>
        Complete(operation, acknowledged ? "✓ " + Amount(clean) + " PASTED" : "PASTE UNCONFIRMED", !acknowledged);

    // Shows a notice that outlives the default two seconds, for results the user has to read (dev tools).
    internal void Announce(string message, bool failed = false, TimeSpan? duration = null)
    {
        var operation = Begin();
        Complete(operation, message, failed);
        if (duration is { } custom) timer.Interval = custom;
    }

    internal void Complete(long operation, string message, bool failed = false)
    {
        if (operation != revision) return;
        timer.Stop();
        notice = message;
        timer.Interval = TimeSpan.FromSeconds(failed ? 4 : 2);
        timer.Start();
        Changed?.Invoke();
    }

    internal void Update(TerminalFrame? frame, CellSelection? selection, int above, bool userAction, int newLines, bool unseenOutput)
    {
        if (userAction) revision++;
        if (selection is null && above == 0 && context is null && (!userAction || notice is null)) return;
        var next = frame is not null && selection is { } range && range.Start != range.End
            ? Selection(frame, range)
            : unseenOutput ? $"↑ {above}  ·  ↓ NEW OUTPUT"
            : newLines > 0 ? $"↑ {above}  ·  ↓ {newLines} NEW {(newLines == 1 ? "LINE" : "LINES")}"
            : above > 0 ? $"↑ {Lines(above)} ABOVE" : null;
        if (!userAction && context == next) return;
        context = next;
        if (userAction) ClearNotice();
        else if (notice is null) Changed?.Invoke();
    }

    internal static string Selection(TerminalFrame frame, CellSelection range)
    {
        int rows = range.Last.Row - range.First.Row + 1;
        return (rows > 1 ? Lines(rows) : Characters(TerminalGrid.Copy(frame, range))) + " SELECTED";
    }

    internal static string Amount(string text)
    {
        int breaks = text.AsSpan().Count('\n');
        return breaks > 0 ? Lines(breaks + 1) : Characters(text);
    }

    private static string Lines(int count) => count == 1 ? "1 LINE" : $"{count} LINES";

    private static string Characters(string text)
    {
        int count = new StringInfo(text).LengthInTextElements;
        return count == 1 ? "1 CHAR" : $"{count} CHARS";
    }
}
