namespace AL.Desktop;

internal sealed record DevPreview(Func<DesktopPreferences> Read, Action<DesktopPreferences> Set,
    Action<TerminalTheme> Apply, Func<string, CancellationToken, Task> Save);

internal sealed class DevThemes(DevTerminals terminals, DevLifetime life, WindowTheme look, DevPreview preview)
{
    private static readonly TimeSpan CycleDelay = TimeSpan.FromMilliseconds(1200);
    private readonly EffectsOverride effects = new();
    private CancellationTokenSource? active;

    internal bool EffectsActive => effects.Active;
    internal bool Running => active is not null;
    internal void Stop() => active?.Cancel();

    internal async Task ScreenshotAsync()
    {
        var target = terminals.Focused();
        var folder = Path.Combine(DevMode.Directory, "screens", DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        try
        {
            var saved = await CaptureAsync(TerminalTheme.All, folder);
            target.Notify($"{saved} screenshots saved");
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            target.Notify("Screenshots failed: " + error.Message, failed: true);
        }
    }

    // Applies each theme without committing it, saves the window as <theme>.png and restores the committed theme.
    internal async Task<int> CaptureAsync(IReadOnlyList<TerminalTheme> themes, string folder,
        CancellationToken cancellation = default)
    {
        if (life.Ending) return 0;
        var cancel = BeginTour(cancellation, out var tour, themes);
        try
        {
            return await ThemeTourRunner.RunAsync(tour, async theme =>
            {
                await preview.Save(Path.Combine(folder, WindowPngCapture.FileName(theme.Name)), cancel.Token);
            }, cancel.Token);
        }
        finally { EndTour(cancel); }
    }

    internal async Task CycleAsync()
    {
        if (active is not null)
        {
            Stop();
            return;
        }
        var target = terminals.Focused();
        var cancel = BeginTour(default, out var tour, TerminalTheme.All);
        try
        {
            target.Notify("Cycling themes · Esc stops");
            var shown = await ThemeTourRunner.RunAsync(tour, theme => Task.Delay(CycleDelay, cancel.Token), cancel.Token);
            target.Notify($"{shown} themes shown");
        }
        finally { EndTour(cancel); }
    }

    private CancellationTokenSource BeginTour(CancellationToken outer, out ThemeTour tour, IReadOnlyList<TerminalTheme> themes)
    {
        if (active is not null) throw new InvalidOperationException("A theme tour is already running.");
        var cancel = CancellationTokenSource.CreateLinkedTokenSource(outer, life.Token);
        active = cancel;
        tour = new ThemeTour(themes, look.Committed, item => { if (!life.Ending) preview.Apply(item); });
        return cancel;
    }

    private void EndTour(CancellationTokenSource cancel)
    {
        if (ReferenceEquals(active, cancel)) active = null;
        cancel.Dispose();
    }

    internal void ToggleEffects()
    {
        var target = terminals.Focused();
        var next = effects.Toggle(preview.Read(), look.ReducedEffects);
        preview.Set(next);
        preview.Apply(look.Committed);
        target.Notify(effects.Active
            ? $"Shadows and fades {(next.ReducedEffects == true ? "off" : "on")} (temporary)" : "Shadows and fades restored");
    }

    internal void Reset()
    {
        Stop();
        if (effects.Restore(preview.Read()) is not { } restored) return;
        preview.Set(restored);
        preview.Apply(look.Committed);
    }
}
