using AL.Desktop;

internal static class PaletteOrderChecks
{
    internal static async Task RunAsync()
    {
        static WorkspaceCommand Command(string title, PaletteCategory category = PaletteCategory.App,
            string aliases = "", string? reason = null) =>
            new(title, "", () => Task.CompletedTask, aliases, category, UnavailableReason: reason);

        var state = new PaletteState();
        var blocked = Command("Split", reason: CommandAvailability.NoTerminal);
        var alias = Command("Divide", aliases: "split");
        var substring = Command("Unsplit");
        var word = Command("Pane split");
        var prefix = Command("Split down");
        state.Open([blocked, substring, alias, word, prefix]);
        state.Filter("split");
        Check(state.Results.SequenceEqual(new[] { prefix, word, alias, substring, blocked }),
            "available first, then prefix, word prefix, alias and substring");

        await state.ExecuteAsync(alias, static () => { });
        var later = Command("Another", aliases: "split");
        state.Open([later, alias]);
        state.Filter("split");
        Check(state.Results.SequenceEqual(new[] { alias, later }), "the command that ran comes first among equals");

        var window = Command("New window", PaletteCategory.Window);
        var terminal = Command("Paste", PaletteCategory.Terminal, reason: CommandAvailability.NoTerminal);
        var find = Command("Find in terminal", PaletteCategory.Terminal);
        state.Open([window, terminal, find, alias]);
        state.Filter("");
        Check(state.Results.SequenceEqual(new[] { alias, find, terminal, window }), "recent, then the groups");
        Check(state.Headings.SequenceEqual(new[] { "Recent", "Terminal", null, "Window" }), "group headings");

        var recents = new PaletteRecents();
        var many = Enumerable.Range(0, 7).Select(index => Command($"Command {index}")).ToArray();
        foreach (var command in many) recents.Record(command);
        Check(recents.Age(many[6]) == 0 && recents.Age(many[2]) == 4 && recents.Age(many[1]) == int.MaxValue,
            "five commands are remembered");

        var empty = new CommandAvailability(HasTerminal: false, ToolPage: true, Offline: true, IsBusy: false);
        Check(empty.Screen == CommandAvailability.NoTerminal && empty.Host == CommandAvailability.HostOffline,
            "an empty window names what is missing");
        var close = new WorkspaceCloseTarget(null, null).Command(() => Task.CompletedTask, "");
        Check(close is null, "an empty window has nothing to close");
    }

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException($"Palette order: {message}");
    }
}
