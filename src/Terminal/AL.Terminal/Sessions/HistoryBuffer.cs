using AL.Session.Contracts;

namespace AL.Terminal;

// One immutable, on-demand text snapshot per terminal. Readers of the same snapshot
// share strings. A newer snapshot evicts the old cursor rather than mixing two grids.
internal sealed class HistoryBuffer
{
    private long position = -1;
    private string[] rows = [];
    internal int Count => rows.Length;

    internal void Clear()
    {
        position = -1;
        rows = [];
    }

    internal TerminalHistoryPage Read(long offset, int before, int count, long current, bool alternate,
        int retained, Func<int, string[]> capture)
    {
        if (offset < 0 || before is < 0 or > TerminalHistoryPage.Capacity ||
            count is < 1 or > TerminalHistoryPage.Limit)
            throw new ArgumentOutOfRangeException(nameof(count));
        if (alternate || (position != offset && current != offset))
            return TerminalHistoryPage.Expired(offset);
        if (position != offset)
        {
            rows = capture(retained);
            position = offset;
        }
        if (before > rows.Length) return TerminalHistoryPage.Expired(offset);
        int end = rows.Length - before;
        int start = end;
        int remaining = TerminalHistoryPage.MaxCharacters;
        while (start > 0 && end - start < count && rows[start - 1].Length <= remaining)
            remaining -= rows[--start].Length;
        if (start == end && end != 0) return TerminalHistoryPage.Expired(offset);
        return new(offset, rows.Length, start, rows[start..end], false);
    }
}
