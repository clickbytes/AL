using System.Globalization;
using AL.Memory;

namespace AL.Desktop;

internal sealed record EvidencePacket(AskSource[] Sources, IReadOnlyDictionary<string, ActivityItem> References);

internal static class AssistantEvidence
{
    internal static bool Matches(ActivityItem item, PaneObservation pane, IReadOnlyDictionary<Guid, Guid> membership) =>
        pane.Session.Id == item.SessionId && !pane.Session.Exited && pane.Generation == item.Generation &&
        pane.Profile == item.ProfileId && membership.GetValueOrDefault(pane.Workspace) == item.ProjectId &&
        item.Target == $"{pane.Workspace:N}/{pane.Screen:N}/{pane.Pane:N}";

    internal static DateTimeOffset Since(int range, DateTimeOffset to) => range switch
    {
        1 => new DateTimeOffset(to.LocalDateTime.Date).ToUniversalTime(),
        2 => to.AddDays(-1),
        3 => to.AddDays(-7),
        4 => to.AddDays(-30),
        5 => DateTimeOffset.MinValue,
        _ => to.AddHours(-12)
    };

    internal static string Project(AssistantOptions options, Guid id) =>
        options.Projects.FirstOrDefault(p => p.Id == id)?.Name ?? "Unknown project";

    internal static string When(ActivityItem item) => item.Occurred.LocalDateTime.ToString("dd MMM · HH:mm",
        CultureInfo.CurrentCulture);

    internal static string Overview(AssistantOptions settings, ActivityPage history, EvidencePacket packet)
    {
        var lines = new List<string>();
        foreach (var group in history.Summary)
        {
            var item = group.Latest;
            var id = packet.References.FirstOrDefault(pair =>
                pair.Value.ProjectId == item.ProjectId && pair.Value.Key == item.Key).Key;
            var reference = id is null ? "" : $" [{id}]";
            lines.Add($"{Project(settings, group.ProjectId)} · {group.Count:N0} · {When(item)} · {item.Title}{reference}");
        }
        return string.Join("\n", lines);
    }

    internal static EvidencePacket Build(AssistantOptions options, IEnumerable<ActivityItem> recent,
        IEnumerable<ActivityItem> waiting)
    {
        var items = waiting.Concat(recent).Where(x =>
            options.Projects.Any(p => p.Id == x.ProjectId)).DistinctBy(x => (x.ProjectId, x.Key)).ToArray();
        var rows = new List<AskSource>();
        var byId = new Dictionary<string, ActivityItem>();
        foreach (var item in items)
        {
            var id = "E" + (rows.Count + 1).ToString(CultureInfo.InvariantCulture);
            var active = item.State == "waiting" && waiting.Contains(item);
            var description = $"{item.Occurred:O} · {(active ? "currently waiting" : "history")} · {item.Title} · {item.Detail}";
            var text = description[..Math.Min(AskEvidence.MaximumSourceText, description.Length)];
            rows.Add(new(id, Project(options, item.ProjectId), text, active));
            byId.Add(id, item);
        }
        var packet = AskProvider.SelectSources(rows).ToArray();
        return new(packet, packet.ToDictionary(x => x.Id, x => byId[x.Id]));
    }
}
