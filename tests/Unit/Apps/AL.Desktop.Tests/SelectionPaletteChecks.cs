using AL.Desktop;

internal static class SelectionPaletteChecks
{
    internal static void Run()
    {
        var commands = new SelectionPalette(Guid.NewGuid(), () => true, (_, _) => Task.FromResult(""))
            .Inspect(canInspect: true, canSplit: false);
        var palette = new PaletteState();
        palette.Open(commands);
        palette.Filter("inspect session resources");
        if (palette.Results.Single().Title != "Inspect terminal resources")
            throw new InvalidOperationException("The terminal resource command must still match its earlier search label.");
    }
}
