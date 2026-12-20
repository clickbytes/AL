namespace AL.Desktop;

// Walks through themes one at a time and always puts the original theme back.
internal sealed class ThemeTour(IReadOnlyList<TerminalTheme> themes, TerminalTheme original, Action<TerminalTheme> apply)
{
    private int next;

    internal bool Active { get; private set; } = true;
    internal TerminalTheme? Current { get; private set; }

    // Shows the next theme; at the end (or when cancelled) restores the original and returns false.
    internal bool MoveNext()
    {
        if (!Active) return false;
        if (next >= themes.Count)
        {
            Cancel();
            return false;
        }
        Current = themes[next++];
        apply(Current);
        return true;
    }

    internal void Cancel()
    {
        if (!Active) return;
        Active = false;
        Current = null;
        apply(original);
    }
}

internal static class ThemeTourRunner
{
    // Runs the tour, calling visit for every theme shown. Returns how many themes were visited completely.
    internal static async Task<int> RunAsync(ThemeTour tour, Func<TerminalTheme, Task> visit, CancellationToken cancellation)
    {
        var visited = 0;
        try
        {
            while (!cancellation.IsCancellationRequested && tour.MoveNext())
            {
                await visit(tour.Current!);
                visited++;
            }
        }
        catch (OperationCanceledException) { }
        finally { tour.Cancel(); }
        return visited;
    }
}
