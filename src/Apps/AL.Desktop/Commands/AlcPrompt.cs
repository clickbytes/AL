using AL.Commands;

namespace AL.Desktop;

internal sealed class AlcPrompt(CommandCatalog catalog, AlcHistory history, ContributedAlcTarget target,
    Guid? capturedView, Func<bool> current)
{
    private readonly CommandContribution[] opened = [.. catalog.Contributions];
    private CapabilityRegistry capabilities => catalog.Registry;

    internal IReadOnlyList<string> History()
    {
        var currentView = current() ? capturedView : null;
        return history.Entries.Where(entry => entry.ViewId is null || entry.ViewId == currentView)
            .Select(entry => entry.Command).Distinct(StringComparer.Ordinal).ToArray();
    }

    internal IReadOnlyList<string> Suggest(string text) => !current() ? [] :
        History().Where(command => command.StartsWith(text.TrimStart(), StringComparison.OrdinalIgnoreCase))
            .Take(8).Concat(SuggestAlc(text, capturedView is not null)).Distinct(StringComparer.Ordinal).ToArray();

    internal string Preview(string text)
    {
        var plan = Plan(text);
        target.Validate(plan.Capability, plan.Intent);
        return plan.Intent switch
        {
            AlcIntent.Write when plan is { Capability.Id: CapabilityRegistry.CpuLimit, Value: 0 } =>
                "Remove the CPU limit",
            AlcIntent.Write => $"Set {plan.Capability.Id} to {plan.Value}",
            AlcIntent.Invoke when catalog.Find(plan.Capability.Id) is { } command =>
                $"Run {command.Title} ({command.Id})",
            AlcIntent.Invoke => $"Run {plan.Capability.Id}",
            _ => $"Read {plan.Capability.Id}"
        };
    }

    internal async Task<CommandOutcome> ExecuteAsync(string text)
    {
        var plan = Plan(text);
        target.Forget();
        var result = await AlcDispatcher.ExecuteAsync(plan, target);
        if (plan.Intent is AlcIntent.Read or AlcIntent.Write)
            history.RecordSuccess(plan, capturedView);
        // An action knows its own severity and whether the window said it already.
        return target.Outcome is { } outcome ? outcome with { Message = result } : new(result);
    }

    // Checked before parsing: a removed contribution must not read as an unknown capability.
    private AlcPlan Plan(string text)
    {
        var id = text.Trim(' ', '\t');
        if (opened.FirstOrDefault(command => command.Id == id) is { } prepared && catalog.Find(id) != prepared)
            throw new InvalidOperationException(ContributedCommands.Changed);
        return AlcParser.Parse(text, capabilities);
    }

    private IReadOnlyList<string> SuggestAlc(string command, bool viewAvailable)
    {
        var prefix = command.TrimStart();
        var equal = prefix.IndexOf('=');
        if (equal >= 0)
        {
            var capability = capabilities.Find(prefix[..equal].TrimEnd());
            if (capability?.Choices is not { } choices || !viewAvailable && capability.Scope == CapabilityScope.View)
                return [];
            var valuePrefix = prefix[(equal + 1)..].Trim().TrimStart('"');
            return choices.Where(c => c.StartsWith(valuePrefix, StringComparison.OrdinalIgnoreCase))
                .Select(c => $"{capability.Id} = \"{c}\"").ToArray();
        }
        return capabilities.Entries.Where(c => viewAvailable || c.Scope == CapabilityScope.Window).Select(c => c.Id)
            .Where(id => id.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)).ToArray();
    }
}
