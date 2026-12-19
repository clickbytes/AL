namespace AL.Desktop;

internal sealed record SessionWindowInfo(WorkspaceContext Workspace, int Screens, bool Include);
internal sealed record SessionTabInfo(Guid Id, bool Current, int Count, string Title);

internal static class SessionTabsPresenter
{
    internal static IEnumerable<SessionTabInfo> Group(SessionWindowInfo[] windows, Guid current)
    {
        var used = windows.Select(w => w.Workspace.DisplayName).OfType<string>().ToHashSet(StringComparer.Ordinal);
        var index = 1;
        foreach (var group in windows.Where(w => w.Include).GroupBy(w => w.Workspace.Id))
        {
            var context = group.First().Workspace;
            var title = context.DisplayName;
            if (title is null)
            {
                while (!used.Add($"Session {index}")) index++;
                title = $"Session {index++}";
                context.DisplayName = title;
            }
            yield return new(group.Key, group.Key == current, group.Sum(w => w.Screens), title);
        }
    }
}
