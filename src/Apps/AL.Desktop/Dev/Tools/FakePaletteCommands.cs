namespace AL.Desktop;

// Do-nothing commands for exercising palette filtering and scroll shadows.
internal static class FakePaletteCommands
{
    internal const string IdPrefix = "dev.tools.fake.";
    private static readonly string[] Words =
        ["alpha", "bravo", "charlie", "delta", "echo", "foxtrot", "golf", "hotel", "india", "juliet"];

    internal static IEnumerable<WorkspaceCommand> Create(int count)
    {
        var categories = Enum.GetValues<PaletteCategory>();
        for (var n = 1; n <= count; n++)
            yield return new($"Fake command {n:000} · {Words[n % Words.Length]}", "", () => Task.CompletedTask,
                "fake filler", categories[n % categories.Length], Id: IdPrefix + n,
                UnavailableReason: n % 10 == 0 ? "Fake command" : null);
    }
}
