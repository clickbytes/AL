using AL.Commands;

internal static class CatalogChecks
{
    internal static void Run(CapabilityRegistry builtIn)
    {
        var schema = builtIn.ExportSchema();
        var catalog = new CommandCatalog(builtIn);
        var changes = 0;
        catalog.Changed += () => changes++;
        Require(ReferenceEquals(catalog.Registry, builtIn), "no contributions keeps the fixed registry");

        var open = new CommandContribution("fixture.open", "Open fixture", CapabilityScope.Window, "fixture.run");
        var close = open with { Id = "fixture.close", Title = "Close fixture", Scope = CapabilityScope.View };
        catalog.Replace("fixture", [open, close]);
        var first = catalog.Registry;
        Require(changes == 1 && catalog.Contributions.SequenceEqual([open, close]), "published as a unit");
        Require(first.Find(open.Id) is
            { Kind: CapabilityKind.Action, Scope: CapabilityScope.Window, ExecutePermission: "fixture.run" } &&
            catalog.SourceOf(close.Id) == "fixture", "contributed capability");
        Require(ReferenceEquals(first.Find(CapabilityRegistry.Theme), builtIn.Find(CapabilityRegistry.Theme)),
            "fixed entries keep their instances");
        var history = new AlcHistory(builtIn);
        Require(history.RecordSuccess(AlcParser.Parse(CapabilityRegistry.Theme, first)), "history accepts a fixed entry");
        Require(AlcParser.Parse(open.Id, first).Intent == AlcIntent.Invoke, "parser reads a contribution");

        CommandContribution[] refused =
        [
            open with { Title = "Duplicate in one update" },
            open with { Id = "FIXTURE.open" },
            open with { Id = CapabilityRegistry.NewSession },
            open with { Id = "1fixture" },
            open with { Id = "fixture..open" },
            open with { Id = "fixture open" },
            open with { Id = " fixture.other" },
            open with { Id = "" },
            open with { Id = "a" + new string('b', AlcParser.MaximumLength) },
            open with { Id = "fixture.blank", Title = " " },
            open with { Id = "fixture.free", ExecutePermission = "" },
        ];
        foreach (var bad in refused)
        {
            Refused(() => catalog.Replace("fixture", [open, bad]));
            Require(changes == 1 && ReferenceEquals(catalog.Registry, first) &&
                catalog.Contributions.SequenceEqual([open, close]), $"refused update changed nothing: {bad.Id}");
        }
        Refused(() => catalog.Replace("other", [open]));

        catalog.Replace("other", [open with { Id = "other.open" }]);
        catalog.Replace("fixture", [close]);
        Require(catalog.Find(open.Id) is null && catalog.Registry.Find(open.Id) is null &&
            catalog.Find("other.open") is not null && first.Find(open.Id) is not null,
            "one source replaced; earlier snapshot untouched");
        catalog.Replace("fixture", []);
        catalog.Replace("other", []);
        Require(ReferenceEquals(catalog.Registry, builtIn) && changes == 5, "all withdrawn");
        Require(builtIn.ExportSchema() == schema, "built-in schema unchanged");

        var id = Guid.Parse("0123456789abcdef0123456789abcdef");
        var profile = new AgentCommandProfile(id, "claude", "Claude Code", "Work");
        var command = AgentCommands.Contributions([profile]).Single();
        Require(command == new CommandContribution("agent.claude.p0123456789abcdef0123456789abcdef",
            "Start Claude Code: Work", CapabilityScope.Window, "agent.session.start"), "agent command");
        var renamed = AgentCommands.Contributions([profile with { ProfileName = "Home" }]).Single();
        Require(renamed == command with { Title = "Start Claude Code: Home" }, "rename changes only the title");
        catalog.Replace("agents", [command]);
    }

    private static void Refused(Action run)
    {
        try { run(); }
        catch (ArgumentException) { return; }
        throw new InvalidOperationException("Expected the update to be refused.");
    }

    private static void Require(bool success, string check)
    {
        if (!success) throw new InvalidOperationException(check);
    }
}
