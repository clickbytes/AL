using AL.Desktop;

internal static class PaletteChecks
{
    internal static async Task RunAsync()
    {
        var state = new PaletteState();
        int executed = 0;
        var first = new WorkspaceCommand("Rename pane…", "", () => { executed++; return Task.CompletedTask; },
            "rename terminal", PaletteCategory.Pane, "Backend / API");
        var second = first with { Target = "Backend / Logs", UnavailableReason = "Select the panel first." };
        state.Open([first, second, first]);
        state.Filter("rename pane backend");
        if (state.Results.Length != 2) throw new InvalidOperationException("Palette lost a distinct target.");
        await state.ExecuteAsync(second, () => throw new InvalidOperationException("Blocked command dismissed the palette."));
        state.Filter("rename terminal API");
        if (!ReferenceEquals(state.Results.Single(), first))
            throw new InvalidOperationException("Palette alias and target search returned the wrong command.");
        await state.ExecuteAsync(first, state.Close);
        if (executed != 1 || state.Results.Length != 0)
            throw new InvalidOperationException("Palette did not execute exactly the selected action.");

        CheckIdentity(first);
        CheckRanking(first);
        await CheckRepeatedEnterAsync();
    }

    private static void CheckIdentity(WorkspaceCommand template)
    {
        var state = new PaletteState();
        var pane = template with { Id = "pane.focus", TargetId = Guid.NewGuid() };
        var other = pane with { TargetId = Guid.NewGuid() };
        var small = pane with { Id = "font.set", Variant = "12" };
        var large = small with { Variant = "16" };
        state.Open([pane, other, pane with { Title = "Translated", Target = "New label" }, small, large]);
        state.Filter("");
        if (!state.Results.SequenceEqual(new[] { pane, other, small, large }))
            throw new InvalidOperationException("Palette identity must distinguish operation, target and variant.");
    }

    private static void CheckRanking(WorkspaceCommand template)
    {
        var state = new PaletteState();
        var exact = template with { Title = "Find" };
        var prefix = template with { Title = "Find next" };
        var alias = template with { Title = "Search", Aliases = "find" };
        var target = template with { Target = "Find" };
        state.Open([target, alias, prefix, exact]);
        state.Filter("  FIND  ");
        if (!state.Results.SequenceEqual(new[] { exact, prefix, alias, target }))
            throw new InvalidOperationException("Title, prefix, alias and target ranking changed.");
        state.Filter("panel api");
        if (state.Results.Length != 3) throw new InvalidOperationException("Panel alias lost the target filter.");

        var detach = template with { Title = "Detach screen", Category = PaletteCategory.Screen,
            Id = "screen.detach", Aliases = "close" };
        var close = template with { Title = "Close window", Id = "window.close" };
        state.Open([close, detach]);
        state.Filter("close");
        if (state.Results.First() != detach || !detach.Matches("detach tab"))
            throw new InvalidOperationException("Close must favor detach and accept tab as a screen alias.");
    }

    private static async Task CheckRepeatedEnterAsync()
    {
        var state = new PaletteState();
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int calls = 0;
        var command = new WorkspaceCommand("Find", "", () => { calls++; return release.Task; });
        state.Open([command]);
        state.Filter("");
        var first = state.ExecuteAsync(command, state.Close);
        await state.ExecuteAsync(command, state.Close);
        release.SetResult();
        await first;
        if (calls != 1) throw new InvalidOperationException("Enter invoked a running action twice.");
    }
}
