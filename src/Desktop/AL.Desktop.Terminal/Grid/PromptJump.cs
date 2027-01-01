namespace AL.Desktop;

/// <summary>Which history offset puts the next marked prompt at the top of the view.</summary>
internal static class PromptJump
{
    /// <param name="rows">Ascending prompt rows, counted from the oldest kept history row.</param>
    /// <param name="history">The history rows at the same output offset.</param>
    /// <returns>Null when there is nothing to move to. Zero is the live screen.</returns>
    internal static int? Target(int[] rows, int history, int historyOffset, bool previous)
    {
        var top = history - historyOffset;
        if (previous)
        {
            for (var i = rows.Length - 1; i >= 0; i--)
                if (rows[i] < top) return history - rows[i];
            return null;
        }
        foreach (var row in rows)
            if (row > top && row < history) return history - row;
        // A prompt on the live screen cannot reach the top, so the live screen is the last stop.
        return historyOffset > 0 ? 0 : null;
    }
}
