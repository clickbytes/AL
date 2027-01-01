using AL.Desktop;
using AL.Extensions;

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
        CheckIdentityCollisions(first);
        CheckExtensionOperations();
        await CheckProviderRechecksAsync();
        await CheckRepeatedEnterAsync();
        await CheckOutdatedAsync();
    }

    // A window can change while the palette is open. The command must not run then, and the person must hear of it.
    private static async Task CheckOutdatedAsync()
    {
        var (current, ran, told) = (true, 0, 0);
        var command = new WorkspaceCommand("Move screen to other window", "", () => { ran++; return Task.CompletedTask; })
            .When(() => current).When(static () => true);
        async Task ChooseAsync(bool changes)
        {
            var state = new PaletteState();
            state.Open([command]);
            state.Filter("move screen");
            current = !changes;
            await state.ExecuteAsync(command, state.Close, () => told++);
        }
        await ChooseAsync(changes: true);
        if (ran != 0 || told != 1) throw new InvalidOperationException("An outdated command was dropped without a word.");
        await ChooseAsync(changes: false);
        if (ran != 1 || told != 1) throw new InvalidOperationException("A current command did not run once.");
        Console.WriteLine("PASS an outdated palette command does not run and says so");
    }

    private static void CheckIdentityCollisions(WorkspaceCommand template)
    {
        var state = new PaletteState();
        var original = template with { Id = "settings.test", TargetId = Guid.NewGuid() };
        var collision = original with { Title = "Other action" };
        try
        {
            state.Open([original, collision]);
            throw new InvalidOperationException("Palette identity collision was silently deduplicated.");
        }
        catch (InvalidOperationException failure) when (failure.Message.StartsWith("Palette command identity collision", StringComparison.Ordinal)) { }

        var alias = collision with { IdentityAlias = true };
        if (!state.Open([original, alias]))
            throw new InvalidOperationException("Explicit command alias was rejected.");
        state.Filter("");
        if (state.Results.Length != 1 || !ReferenceEquals(state.Results[0], original))
            throw new InvalidOperationException("Explicit command alias did not preserve the first registration.");
    }

    private static void CheckExtensionOperations()
    {
        static ExtensionPackage Package(string id) => new(id, new(id, id, new Version(1, 0), "runtime", "tool.exe", 1, 0,
            default, true, new ExtensionLimits(1, 1, 1),
            [new ExtensionCapability("report.run", default, default, "Run the report", null, default)], []), "", "");

        var operations = ExtensionPalette.Operations([Package("first"), Package("second")], () => Task.CompletedTask)
            .ToArray();
        var state = new PaletteState();
        state.Open(operations);
        state.Filter("report.run");
        if (state.Results.Length != 2 || state.Results.Select(command => command.Target).Distinct().Count() != 2)
            throw new InvalidOperationException("Two extensions with one operation name need two named entries.");
    }

    private static async Task CheckProviderRechecksAsync()
    {
        var enabled = true;
        var opened = 0;
        var command = new WorkspaceCommand("Theme", "", () =>
        {
            opened++;
            return Task.CompletedTask;
        }).When(() => enabled);
        var state = new PaletteState();
        state.Open([command]);
        state.Filter("");
        enabled = false;
        await state.ExecuteAsync(command, static () => { });
        if (opened != 0) throw new InvalidOperationException("The palette ran a command that is no longer available.");
    }

    private static void CheckIdentity(WorkspaceCommand template)
    {
        var state = new PaletteState();
        var pane = template with { Id = "pane.focus", TargetId = Guid.NewGuid() };
        var other = pane with { TargetId = Guid.NewGuid() };
        var small = pane with { Id = "font.set", Variant = "12" };
        var large = small with { Variant = "16" };
        state.Open([pane, other, pane with { Title = "Translated", Target = "New label", IdentityAlias = true }, small, large]);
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

        var screen = template with { Title = "Close screen", Category = PaletteCategory.Screen,
            Id = "screen.close" };
        if (!screen.Matches("close tab")) throw new InvalidOperationException("Tab must be a screen alias.");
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
        if (!state.IsRunning || state.Open([command]))
            throw new InvalidOperationException("Closing the list released a running command.");
        await state.ExecuteAsync(command, state.Close);
        release.SetResult();
        await first;
        if (state.IsRunning || !state.Open([command]))
            throw new InvalidOperationException("The palette stayed blocked after completion.");
        if (calls != 1) throw new InvalidOperationException("Enter invoked a running action twice.");
    }
}
