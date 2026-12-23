namespace AL.Workspaces;

internal static class WorkspaceSnapshotValidation
{
    internal const int MaximumPayloadBytes = 256 * 1024;
    private const int MaximumWindows = 8, MaximumTabs = 24, MaximumPanes = 4, MaximumScreenDepth = 24;

    internal static void Validate(WorkspaceSnapshot snapshot)
    {
        if (snapshot.Info is not { } info || !WorkspaceSnapshotCodec.IsSupported(info.SchemaVersion) ||
            info.Id == Guid.Empty || info.WorkspaceId == Guid.Empty || info.CreatedUtc == default || info.CreatedUtc.Offset != TimeSpan.Zero ||
            !Enum.IsDefined(info.Kind) || info.Name is { } name &&
            (string.IsNullOrWhiteSpace(name) || name.Length > WorkspaceSnapshot.MaximumNameLength || name.Any(char.IsControl)) ||
            info.Kind == WorkspaceSnapshotKind.Named && info.Name is null)
            throw new InvalidDataException("Invalid workspace snapshot metadata.");

        if (snapshot.Windows is not { Length: > 0 and <= MaximumWindows })
            throw new InvalidDataException("Invalid workspace window count.");
        if (info.SchemaVersion >= WorkspaceSnapshot.MarkerSchemaVersion &&
            snapshot.Windows.Select(window => window?.MarkerId).Distinct(StringComparer.Ordinal).Skip(1).Any())
            throw new InvalidDataException("Workspace windows disagree on the session marker.");

        var ids = new HashSet<Guid>();
        foreach (var window in snapshot.Windows)
        {
            if (window is null || !Unique(ids, window.Id) || !Enum.IsDefined(window.Mode) || !Identifier(window.ThemeId) || !ValidMarker(window.MarkerId, info.SchemaVersion) ||
                window.Tabs is not { Length: > 0 and <= MaximumTabs } ||
                !window.Tabs.Any(tab => tab?.Id == window.ActiveTabId))
                throw new InvalidDataException("Invalid workspace window.");
            foreach (var tab in window.Tabs)
            {
                if (tab is null || !Unique(ids, tab.Id) || !ValidLabel(tab.DisplayName, info.SchemaVersion) || !ValidMarker(tab.MarkerId, info.SchemaVersion)) throw new InvalidDataException("Invalid workspace tab.");
                var paneIds = new HashSet<Guid>();
                ValidateNode(tab.Root, 0, ids, paneIds, info.SchemaVersion);
                if (!paneIds.Contains(tab.ActivePaneId)) throw new InvalidDataException("Invalid active workspace pane.");
            }
            if (info.SchemaVersion == WorkspaceSnapshot.LegacySchemaVersion && window.ScreenLayout is not null)
                throw new InvalidDataException("Legacy workspace snapshot cannot contain a screen layout.");
            if (window.ScreenLayout is { } layout)
            {
                var screens = new HashSet<Guid>();
                ValidateScreenLayout(layout, 0, screens);
                if (screens.Count == 0 || screens.Any(id => !window.Tabs.Any(tab => tab.Id == id)))
                    throw new InvalidDataException("Screen layout references a foreign tab.");
                var visible = WorkspaceScreenLayoutOperations.Leaves(layout).ToHashSet();
                if (!visible.Contains(window.ActiveTabId))
                    throw new InvalidDataException("Active screen is not visible.");
            }
        }
    }

    private static void ValidateScreenLayout(WorkspaceScreenLayout? node, int depth, HashSet<Guid> screens)
    {
        if (node is null || depth >= MaximumScreenDepth)
            throw new InvalidDataException("Invalid screen tree depth.");
        switch (node)
        {
            case WorkspaceScreenLeaf leaf when leaf.ScreenId != Guid.Empty && screens.Add(leaf.ScreenId): return;
            case WorkspaceScreenSplit split when Enum.IsDefined(split.Axis) && split.FirstPercent is >= 10 and <= 90:
                ValidateScreenLayout(split.First, depth + 1, screens);
                ValidateScreenLayout(split.Second, depth + 1, screens);
                return;
            default: throw new InvalidDataException("Invalid screen tree node.");
        }
    }

    private static bool ValidLabel(string? value, int schema) => value is null ||
        schema >= WorkspaceSnapshot.DisplayNameSchemaVersion && !string.IsNullOrWhiteSpace(value) &&
        value.Length <= WorkspaceSnapshot.MaximumNameLength && !value.Any(char.IsControl);

    private static bool ValidMarker(string? value, int schema) => value is null ||
        schema >= WorkspaceSnapshot.MarkerSchemaVersion && Identifier(value);

    private static void ValidateNode(WorkspaceNodeSnapshot? node, int depth, HashSet<Guid> ids, HashSet<Guid> panes, int schema)
    {
        if (node is null || depth >= MaximumPanes || !Unique(ids, node.Id))
            throw new InvalidDataException("Invalid workspace tree identity or depth.");
        switch (node)
        {
            case WorkspacePaneSnapshot pane when Identifier(pane.ProfileId) && ValidLabel(pane.DisplayName, schema) &&
                (pane.ConnectionProfileId is null && pane.ConnectionDestination is null ||
                    schema >= WorkspaceSnapshot.ConnectionSchemaVersion && pane.ConnectionProfileId is { } connectionId && connectionId != Guid.Empty) &&
                (pane.ConnectionDestination is null || schema >= WorkspaceSnapshot.ConnectionSchemaVersion &&
                    pane.ConnectionDestination.Length <= 600 && !string.IsNullOrWhiteSpace(pane.ConnectionDestination) &&
                    !pane.ConnectionDestination.Any(char.IsControl)) &&
                (pane.AgentProfileId is null || schema >= WorkspaceSnapshot.AgentProfileSchemaVersion &&
                    pane.AgentProfileId != Guid.Empty && pane.ConnectionProfileId is null) &&
                (pane.WorkingDirectoryId is null || Identifier(pane.WorkingDirectoryId)) &&
                pane.FontSizeDip is null or (>= 6 and <= 72) &&
                (pane.Session is null || pane.Session.OwnerGeneration != Guid.Empty && pane.Session.SessionId != Guid.Empty):
                panes.Add(pane.Id);
                if (panes.Count > MaximumPanes) throw new InvalidDataException("Too many workspace panes.");
                break;
            case WorkspaceSplitSnapshot split when Enum.IsDefined(split.Axis) && split.FirstPercent is >= 10 and <= 90:
                ValidateNode(split.First, depth + 1, ids, panes, schema);
                ValidateNode(split.Second, depth + 1, ids, panes, schema);
                break;
            default:
                throw new InvalidDataException("Invalid workspace tree node.");
        }
    }

    private static bool Unique(HashSet<Guid> ids, Guid id) => id != Guid.Empty && ids.Add(id);

    private static bool Identifier(string? id) => id is { Length: > 0 and <= 64 } && char.IsAsciiLetterOrDigit(id[0]) &&
        id.All(character => char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or '-');
}
