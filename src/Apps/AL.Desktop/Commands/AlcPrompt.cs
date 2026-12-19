using AL.Commands;

namespace AL.Desktop;

internal sealed class AlcPrompt(CapabilityRegistry capabilities, AlcHistory history, IAlcTarget target,
    Guid? capturedView, Func<bool> current)
{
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
        var plan = AlcParser.Parse(text, capabilities);
        target.Validate(plan.Capability, plan.Intent);
        return plan.Intent switch
        {
            AlcIntent.Write => $"Set {plan.Capability.Id} to {plan.Value}",
            AlcIntent.Invoke => $"Run {plan.Capability.Id}",
            _ => $"Read {plan.Capability.Id}"
        };
    }

    internal async Task<string> ExecuteAsync(string text)
    {
        var plan = AlcParser.Parse(text, capabilities);
        var result = await AlcDispatcher.ExecuteAsync(plan, target);
        if (plan.Intent is AlcIntent.Read or AlcIntent.Write)
            history.RecordSuccess(plan, capturedView);
        return result;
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
