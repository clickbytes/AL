using AL.Desktop;

/// <summary>The rules of the command registry, with sources that list fixed commands.</summary>
internal static class CommandRegistryChecks
{
    internal static void Run()
    {
        var (available, runs) = (true, 0);
        var first = new WorkspaceCommand("First", "", () => { runs++; return Task.CompletedTask; }, Id: "one");
        var second = new WorkspaceCommand("Second", "", () => Task.CompletedTask, Id: "two", Variant: "left");
        var developer = new WorkspaceCommand("Developer", "", () => Task.CompletedTask, Id: "dev");
        var registry = Registry(() => available, Source("screens", first), Source("panes", second),
            Source("developer", developer));
        // The fake sources read nothing of the context.
        CommandContext context = null!;

        var all = registry.Commands(context).ToArray();
        Check(all.Select(command => command.Id).SequenceEqual(["one", "two", "dev"]),
            "the sources in their order and the developer commands last");
        Check(all[0].Shortcut == "Ctrl+1" && all[2].Shortcut == "", "a shortcut for all but developer commands");
        available = false;
        all[0].Execute().GetAwaiter().GetResult();
        Check(runs == 0 && !all[0].Current(), "nothing runs while the window cannot run a command");
        available = true;
        all[0].Execute().GetAwaiter().GetResult();
        Check(runs == 1, "the command runs");
        Check(registry.Find(context, "two", "left")?.Title == "Second" && registry.Find(context, "two") is null &&
            registry.Find(context, "three") is null, "one command by its ID and variant");
        Check(registry.Collisions(context).Length == 0, "different commands do not collide");

        var copy = first with { Title = "First again" };
        Check(Registry(() => true, Source("screens", first), Source("panes", copy), Source("developer"))
            .Collisions(context) is ["ONE: screens, panes"], "two sources with one command are found");
        Check(Registry(() => true, Source("screens", first), Source("panes", copy with { IdentityAlias = true }),
            Source("developer")).Collisions(context).Length == 0, "a second name for a command is not a collision");
        Console.WriteLine("PASS command registry order, lookup and two sources with one command");
    }

    private static CommandRegistry Registry(Func<bool> available, ICommandSource first, ICommandSource second,
        ICommandSource developer) =>
        new([first, second], developer, available, command => command with { Shortcut = "Ctrl+1" });

    private static DelegatedCommands Source(string name, params WorkspaceCommand[] commands) =>
        new(name, _ => commands);

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException("Command registry: " + message);
    }
}
