using System.Globalization;
using AL.Workspaces;

namespace AL.Desktop;

internal sealed record BudgetDraft(string Project, string Total, Dictionary<Guid, string> Screens)
{
    internal Dictionary<WorkspaceSessionLink, string> Terminals { get; init; } = [];

    internal static BudgetDraft From(WorkspaceBudget policy) => new(policy.Project, Format(policy.SessionCpu),
        policy.Screens.ToDictionary(p => p.Key, p => Format(p.Value))) { Terminals = policy.Terminals.ToDictionary(p => p.Key, p => Format(p.Value)) };

    // A draft of the editor holds only what it shows. A saved limit of a hidden screen stays and is no edit.
    internal bool Matches(WorkspaceBudget policy)
    {
        var original = From(policy);
        return Project == original.Project && Total == original.Total &&
            Terminals.All(p => p.Value == original.Terminals.GetValueOrDefault(p.Key, "")) &&
            Screens.All(p => p.Value == original.Screens.GetValueOrDefault(p.Key, ""));
    }

    internal WorkspaceBudget Parse(WorkspaceBudget saved, IEnumerable<Guid> shown)
    {
        var values = new Dictionary<Guid, int>(saved.Screens);
        foreach (var id in shown)
            if (Read(Screens.GetValueOrDefault(id)) is int value) values[id] = value;
            else values.Remove(id);
        var terminals = new Dictionary<WorkspaceSessionLink, int>(saved.Terminals);
        foreach (var (link, text) in Terminals)
        {
            var parsed = Read(text);
            if (parsed > AL.Session.Contracts.TerminalResourceSnapshot.CpuPolicyMaxBasisPoints)
                throw new InvalidOperationException($"A terminal override can be at most {ResourceFormatting.Percent(AL.Session.Contracts.TerminalResourceSnapshot.CpuPolicyMaxBasisPoints)}.");
            if (parsed is int cap) terminals[link] = cap;
            else terminals.Remove(link);
        }
        return new(Project.Trim(), Read(Total), values) { Terminals = terminals };
    }

    private static string Format(int? points) => points is int value ?
        (value / 100m).ToString("0.##", CultureInfo.InvariantCulture) : "";

    private static int? Read(string? text)
    {
        var input = text?.Trim();
        if (string.IsNullOrEmpty(input)) return null;
        if (!decimal.TryParse(input.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)
            || value is < 0.01m or > 100m || value * 100 != decimal.Truncate(value * 100))
            throw new InvalidOperationException("Enter 0.01–100% with at most two decimal places.");
        return (int)(value * 100);
    }
}

internal sealed class BudgetSelection
{
    private readonly Dictionary<Guid, BudgetDraft> drafts = [];
    internal int Count => drafts.Count;
    internal bool Dirty(Guid id) => drafts.ContainsKey(id);
    internal BudgetDraft Get(Guid id, WorkspaceBudget saved) => drafts.GetValueOrDefault(id) ?? BudgetDraft.From(saved);
    internal void Remember(Guid id, WorkspaceBudget saved, BudgetDraft draft)
    {
        if (draft.Matches(saved)) Forget(id);
        else drafts[id] = draft;
    }
    internal void Forget(Guid id) => drafts.Remove(id);
}
