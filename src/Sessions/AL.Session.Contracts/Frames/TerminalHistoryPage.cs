using System.Globalization;

namespace AL.Session.Contracts;

// Row identities are (session, snapshot offset, index), never hashes of displayed text.
// Before is exclusive and measured backwards from the end of the frozen scrollback.
public sealed record TerminalHistoryPage(long Offset, int Total, int First, string[] Rows, bool Evicted)
{
    public const int Limit = 100;
    public const int Capacity = 10_000;
    /// <summary>A new terminal can keep fewer lines above its screen.</summary>
    public static bool IsScrollback(int lines) => lines is 1_000 or 5_000 or Capacity;
    public const int MaxCharacters = 128 * 1024;
    public const string Operation = "history";
    public static TerminalHistoryPage Expired(long offset) => new(offset, 0, 0, [], true);

    public static bool TryParse(string? cursor, out long offset, out int before, out int count)
    {
        offset = before = count = 0;
        return cursor is { Length: <= 32 } && cursor.Split('/') is [var at, var skip, var take] &&
            long.TryParse(at, NumberStyles.None, CultureInfo.InvariantCulture, out offset) &&
            int.TryParse(skip, NumberStyles.None, CultureInfo.InvariantCulture, out before) && before <= Capacity &&
            int.TryParse(take, NumberStyles.None, CultureInfo.InvariantCulture, out count) && count is >= 1 and <= Limit;
    }
}

public interface ITerminalHistory
{
    TerminalHistoryPage ReadPage(long offset, int before, int count);
}
