using AL.Commands;

internal static class HistoryChecks
{
    internal static void Run(CapabilityRegistry registry)
    {
        var view = Guid.NewGuid();
        var firstWindow = new AlcHistory(registry);
        var secondWindow = new AlcHistory(registry);
        var font = AlcParser.Parse("  terminal.style.font.size\t= 016  ", registry);
        var theme = AlcParser.Parse("terminal.style.theme = \"Midnight\"", registry);
        var split = AlcParser.Parse("terminal.view.split", registry);
        var read = AlcParser.Parse("terminal.style.font.size", registry);
        Require(firstWindow.RecordSuccess(font, view), "valid typed font write");
        Require(firstWindow.RecordSuccess(theme, view), "valid typed theme write");
        Require(firstWindow.RecordSuccess(split, view), "valid registered action");
        Require(firstWindow.RecordSuccess(read, view), "valid property read");
        Require(firstWindow.Entries.SequenceEqual([
            new("terminal.style.font.size", view),
            new("terminal.view.split", view),
            new("terminal.style.theme = \"Midnight\"", null),
            new("terminal.style.font.size = 16", view),
        ]), "canonical newest-first commands and scope");
        Require(secondWindow.Entries.Count == 0, "window histories are independent");

        const string privateText = "synthetic-private-value";
        Require(!firstWindow.RecordSuccess(theme with { Value = privateText }), "unregistered choice rejected");
        Require(!firstWindow.RecordSuccess(split with { Value = privateText }), "action arguments rejected");
        Require(!firstWindow.RecordSuccess(font with { Value = 73 }), "out-of-range write rejected");
        Require(!firstWindow.RecordSuccess(font with { Capability = font.Capability with { } }),
            "unregistered descriptor instance rejected");
        Require(firstWindow.Entries.Count == 4 &&
            firstWindow.Entries.All(entry => !entry.Command.Contains(privateText, StringComparison.Ordinal)),
            "rejected command text is absent");

        for (var index = 0; index < AlcHistory.Capacity; index++)
            Require(firstWindow.RecordSuccess(font with { Value = 6 + index }, view), "bounded insert");
        Require(firstWindow.Entries.Count == AlcHistory.Capacity &&
            firstWindow.Entries[0].Command == "terminal.style.font.size = 55" &&
            firstWindow.Entries[^1].Command == "terminal.style.font.size = 6", "oldest commands evicted");

        Require(secondWindow.RecordSuccess(split), "optional view association");
        firstWindow.Clear();
        Require(firstWindow.Entries.Count == 0 && secondWindow.Entries.Count == 1, "clear is window-local");
    }

    private static void Require(bool success, string check)
    {
        if (!success) throw new InvalidOperationException(check);
    }
}
