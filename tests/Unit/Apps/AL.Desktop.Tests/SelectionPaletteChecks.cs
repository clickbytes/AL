using AL.Desktop;

internal static class SelectionPaletteChecks
{
    internal static void Run()
    {
        var selection = new SelectionPalette(Guid.NewGuid(), () => true, (_, _) => Task.FromResult(""));
        var palette = new PaletteState();
        palette.Open(
        [
            .. selection.Screen(Guid.NewGuid(), Guid.NewGuid(), (_, _) => Task.CompletedTask,
                "Start the ended terminals on this screen…", _ => Task.CompletedTask, "Screen", "Pane"),
            selection.End(() => true, "", CommandAvailability.NoTerminal)
        ]);
        palette.Filter("restart");
        if (palette.Results.Single().Title != "Start the ended terminals on this screen…")
            throw new InvalidOperationException("The restart command must match its alias.");
        palette.Filter("kill");
        if (palette.Results.Single() is not { UnavailableReason: CommandAvailability.NoTerminal })
            throw new InvalidOperationException("End terminal must be listed with its reason.");
    }
}
