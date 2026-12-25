using AL.Commands;
using AL.Desktop;

internal static class ContributedCommandChecks
{
    internal static async Task RunAsync()
    {
        await using var controller = new SessionController();
        var fixture = new Fixture(controller);

        await CheckSameResultAsync(fixture);
        await CheckConfirmationAsync(fixture);
        await CheckTargetChangeAsync(fixture);
        await CheckPermissionAsync(fixture);
        await CheckUpdateWhileOpenAsync(fixture);
        await CheckAgentsAsync(fixture);
        Console.WriteLine("PASS contributed commands share one path, recheck target and permission and confirm");
    }

    private static async Task CheckSameResultAsync(Fixture fixture)
    {
        var command = fixture.Publish();
        var palette = await fixture.RunPaletteAsync(fixture.Palette(), command.Title);
        var prompt = fixture.Prompt();
        Check(prompt.Suggest("fixture.").Contains(command.Id), "suggestion");
        Check(prompt.Preview(command.Id) == $"Run {command.Title} ({command.Id})", "preview");
        var line = await prompt.ExecuteAsync(command.Id);
        Check(palette == new CommandOutcome("started") && line == palette && fixture.Runs == 2, "same result");
        Check((await fixture.Prompt().ExecuteAsync(CapabilityRegistry.SplitView)).Message == "built-in",
            "fixed action keeps its handler");

        var collision = fixture.Palette().Append(new WorkspaceCommand("Other", "", () => Task.CompletedTask,
            Id: command.Id));
        Check(new PaletteState().Open(collision), "contributed identity is separate from palette operations");
    }

    private static async Task CheckConfirmationAsync(Fixture fixture)
    {
        var command = fixture.Publish(confirmation: true);
        fixture.Answer = false;
        var declined = await fixture.RunPaletteAsync(fixture.Palette(), command.Title);
        Check(declined == new CommandOutcome($"Cancelled: {command.Title}", NoticeSeverity.Information) &&
            await fixture.Prompt().ExecuteAsync(command.Id) == declined && fixture.Runs == 0,
            "a declined command is information");

        fixture.Answer = true;
        Check((await fixture.RunPaletteAsync(fixture.Palette(), command.Title)).Message == "started" &&
            (await fixture.Prompt().ExecuteAsync(command.Id)).Message == "started" && fixture.Runs == 2 &&
            fixture.Questions == 4, "accepted");

        // The check after the answer is the one that counts.
        fixture.Asked = () => fixture.Allowed = false;
        Check((await fixture.RunPaletteAsync(fixture.Palette(), command.Title)).Severity == NoticeSeverity.Warning && fixture.Runs == 2,
            "permission removed while confirming");
        fixture.Allowed = true;
        fixture.Asked = () => fixture.Revision++;
        Check((await fixture.RunPaletteAsync(fixture.Palette(), command.Title)).Severity == NoticeSeverity.Warning && fixture.Runs == 2,
            "target changed while confirming");
        fixture.Asked = null;
    }

    private static async Task CheckTargetChangeAsync(Fixture fixture)
    {
        var command = fixture.Publish();
        var palette = fixture.Palette();
        var prompt = fixture.Prompt();
        prompt.Preview(command.Id);
        fixture.Selected = Guid.NewGuid();
        var outcome = await fixture.RunPaletteAsync(palette, command.Title);
        Check(outcome.Severity == NoticeSeverity.Warning && outcome.Message.StartsWith("The selected screen changed", StringComparison.Ordinal),
            "palette refused on another pane");
        Check(await RefusalAsync(prompt, command.Id) == outcome.Message && fixture.Runs == 0,
            "command line refused on another pane");
    }

    private static async Task CheckPermissionAsync(Fixture fixture)
    {
        var command = fixture.Publish();
        var palette = fixture.Palette();
        var prompt = fixture.Prompt();
        prompt.Preview(command.Id);
        fixture.Allowed = false;
        var outcome = await fixture.RunPaletteAsync(palette, command.Title);
        Check(outcome == CommandOutcome.Refused("Permission fixture.run is not granted.") &&
            await RefusalAsync(prompt, command.Id) == outcome.Message && fixture.Runs == 0, "permission removed");
        Check(fixture.Palette().Single().UnavailableReason == outcome.Message, "palette shows why");
        fixture.Allowed = true;
    }

    private static async Task CheckUpdateWhileOpenAsync(Fixture fixture)
    {
        foreach (var removed in new[] { false, true })
        {
            var command = fixture.Publish();
            var palette = fixture.Palette();
            var prompt = fixture.Prompt();
            prompt.Preview(command.Id);
            if (removed) fixture.Commands.Publish("fixture", [], fixture.Source);
            else fixture.Publish(title: "Renamed fixture");

            var outcome = await fixture.RunPaletteAsync(palette, command.Title);
            Check(outcome.Severity == NoticeSeverity.Warning && outcome.Message.StartsWith("This command changed or was removed", StringComparison.Ordinal),
                "palette refused after update");
            Check(await RefusalAsync(prompt, command.Id) == outcome.Message && fixture.Runs == 0,
                "command line refused after update");
        }
        fixture.Commands.Publish("fixture", [], fixture.Source);
    }

    private static async Task CheckAgentsAsync(Fixture fixture)
    {
        var work = new AgentCommandProfile(Guid.NewGuid(), "claude", "Claude Code", "Work");
        var home = new AgentCommandProfile(Guid.NewGuid(), "codex", "Codex", "Home");
        var started = new List<AgentCommandProfile>();
        var canStart = true;
        void Publish(params AgentCommandProfile[] profiles) => AgentCommandSource.Publish(fixture.Commands, profiles,
            () => canStart, profile =>
            {
                started.Add(profile);
                return Task.FromResult(new CommandOutcome($"agent {profile.ProfileName}", NoticeSeverity.Warning, Said: true));
            });

        Publish(work, home);
        Check(fixture.Palette().Select(item => item.Title).SequenceEqual(
            ["Start Claude Code: Work", "Start Codex: Home"]), "one command per profile");
        var outcome = await fixture.RunPaletteAsync(fixture.Palette(), "Start Codex: Home");
        Check(outcome.Message == "agent Home" && await fixture.Prompt().ExecuteAsync(AgentCommands.Id(home)) == outcome &&
            started.SequenceEqual([home, home]), "handler receives the profile");
        Check(outcome is { Said: true, Severity: NoticeSeverity.Warning },
            "what the window already said keeps its severity and is not posted again, from the palette and the AL command console");

        var prepared = fixture.Palette();
        canStart = false;
        Check((await fixture.RunPaletteAsync(prepared, "Start Codex: Home")).Severity == NoticeSeverity.Warning &&
            started.Count == 2,
            "start permission removed");
        Publish(work);
        Check(fixture.Commands.Find(AgentCommands.Id(home)) is null && fixture.Palette().Count() == 1,
            "removed profile drops its command");
    }

    private static async Task<string> RefusalAsync(AlcPrompt prompt, string text)
    {
        try { await prompt.ExecuteAsync(text); }
        catch (InvalidOperationException failure) { return failure.Message; }
        throw new InvalidOperationException("Command line ran a command that must be refused.");
    }

    private static void Check(bool success, string name)
    {
        if (!success) throw new InvalidOperationException($"Contributed commands: {name}.");
    }

    private sealed class Fixture
    {
        private readonly SessionController controller;
        private readonly CommandCatalog catalog = new(CapabilityRegistry.ForDesktop(
            TerminalTheme.All.Select(theme => theme.Name).ToArray()));

        internal Fixture(SessionController controller)
        {
            this.controller = controller;
            Commands = new(catalog, _ =>
            {
                Questions++;
                Asked?.Invoke();
                return Task.FromResult(Answer);
            });
            Source = new(permission => Allowed && permission == "fixture.run", (_, _) =>
            {
                Runs++;
                return Task.FromResult(new CommandOutcome("started"));
            });
        }

        internal ContributedCommands Commands { get; }
        internal CommandSource Source { get; }
        internal Guid Selected { get; set; } = Guid.NewGuid();
        internal long Revision { get; set; }
        internal bool Allowed { get; set; } = true;
        internal bool Answer { get; set; }
        internal Action? Asked { get; set; }
        internal int Runs { get; private set; }
        internal int Questions { get; private set; }

        internal CommandContribution Publish(string title = "Start fixture", bool confirmation = false)
        {
            Runs = Questions = 0;
            var command = new CommandContribution("fixture.start", title, CapabilityScope.Window, "fixture.run",
                confirmation);
            Commands.Publish("fixture", [command], Source);
            return command;
        }

        private Func<string?> Capture(out CommandTarget target)
        {
            var captured = target = new CommandTarget(controller, Selected, Revision);
            return () => captured.Blocker(controller, Selected, Revision, closing: false);
        }

        private CommandOutcome? reported;

        internal IReadOnlyList<WorkspaceCommand> Palette()
        {
            var view = Selected;
            return Commands.Palette(view, Capture(out _), outcome => reported = outcome).ToArray();
        }

        internal async Task<CommandOutcome> RunPaletteAsync(IReadOnlyList<WorkspaceCommand> items, string title)
        {
            reported = null;
            var state = new PaletteState();
            state.Open(items);
            state.Filter(title);
            await state.ExecuteAsync(state.Results.First(item => item.Title == title), state.Close);
            return reported ?? throw new InvalidOperationException("The palette reported nothing.");
        }

        internal AlcPrompt Prompt()
        {
            var view = Selected;
            var blocker = Capture(out _);
            var target = new ContributedAlcTarget(new BuiltIn(), Commands, view, blocker);
            return new AlcPrompt(catalog, new AlcHistory(catalog.Registry), target, view, () => blocker() is null);
        }
    }

    private sealed class BuiltIn : IAlcTarget
    {
        public void Validate(Capability capability, AlcIntent intent) { }
        public int ReadInteger(string id) => 0;
        public void WriteInteger(string id, int value) { }
        public string ReadChoice(string id) => "";
        public void WriteChoice(string id, string value) { }
        public Task<string> InvokeAsync(string id, CancellationToken cancellation) => Task.FromResult("built-in");
    }
}
