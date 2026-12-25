namespace AL.Desktop;

internal static class KeyboardCatalog
{
    internal static string Describe(ShortcutSelection selection)
    {
        var rows = ShortcutCatalog.Actions
            .Select(action => $"{action.Title} ({action.Scope})\t{selection.Describe(action.Key)}").ToList();
        rows.Add("Select all loaded text (Terminal)\tCommand palette");
        return string.Join('\n', rows);
    }
}
