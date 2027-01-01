using System.Text.Json.Serialization;

namespace AL.Workspaces;

public enum WorkspaceSnapshotKind { Automatic, Named }
public enum WorkspaceWindowMode { Normal, Maximized, FullScreen }
public enum WorkspaceSplitAxis { Horizontal, Vertical }

public sealed record WorkspaceSnapshotInfo(Guid Id, Guid WorkspaceId, DateTimeOffset CreatedUtc,
    string? Name, WorkspaceSnapshotKind Kind, int SchemaVersion);

public sealed record WorkspaceSnapshot(WorkspaceSnapshotInfo Info, WorkspaceWindowSnapshot[] Windows)
{
    public const int CurrentSchemaVersion = 6;
    public const int MaximumNameLength = 80;
    public const int MaximumWindows = 8;
}

/// <param name="ThemeId">The window's own theme, or null when it follows the settings.</param>
public sealed record WorkspaceWindowSnapshot(Guid Id, WorkspaceWindowMode Mode,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ThemeId,
    Guid ActiveTabId, WorkspaceTabSnapshot[] Tabs, WorkspaceScreenLayout? ScreenLayout = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? MarkerId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] WorkspaceDockSnapshot? Dock = null);

/// <param name="Tabs">The names of the tools, such as "details". A name that no tool has is not an error.</param>
public sealed record WorkspaceDockGroup(string Selected, string[] Tabs);

// Only presentation belongs in the layout. Paths, terminal output and live targets stay in the window.
public sealed record WorkspaceDockSnapshot(int Width, bool Visible, bool Pinned, int SplitPercent,
    WorkspaceDockGroup Upper, WorkspaceDockGroup? Lower, bool LowerActive)
{
    public const int MinimumWidth = 232, DefaultWidth = 300, MaximumWidth = 600;
    public const int MinimumSplit = 30, MaximumSplit = 70;
    public const int MaximumViewNameLength = 32;

    [JsonIgnore]
    public string View => LowerActive ? Lower!.Selected : Upper.Selected;
}

public sealed record WorkspaceTabSnapshot(Guid Id, Guid ActivePaneId, WorkspaceNodeSnapshot Root,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? DisplayName = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? MarkerId = null);

[JsonPolymorphic(TypeDiscriminatorPropertyName = "nodeType")]
[JsonDerivedType(typeof(WorkspacePaneSnapshot), "pane")]
[JsonDerivedType(typeof(WorkspaceSplitSnapshot), "split")]
public abstract record WorkspaceNodeSnapshot(Guid Id)
{
    public IEnumerable<WorkspacePaneSnapshot> EnumeratePanes(bool ignoreUnknownNodes = false)
    {
        switch (this)
        {
            case WorkspacePaneSnapshot pane:
                yield return pane;
                break;
            case WorkspaceSplitSnapshot split:
                foreach (var pane in split.First.EnumeratePanes(ignoreUnknownNodes)) yield return pane;
                foreach (var pane in split.Second.EnumeratePanes(ignoreUnknownNodes)) yield return pane;
                break;
            default:
                if (!ignoreUnknownNodes)
                    throw new InvalidDataException("Workspace snapshot contains an unsupported node.");
                break;
        }
    }
}

public sealed record WorkspacePaneSnapshot(Guid Id, string ProfileId, string? WorkingDirectoryId = null,
    int? FontSizeDip = null, WorkspaceSessionLink? Session = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? DisplayName = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? ConnectionProfileId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ConnectionDestination = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? AgentProfileId = null) : WorkspaceNodeSnapshot(Id);

public sealed record WorkspaceSplitSnapshot(Guid Id, WorkspaceSplitAxis Axis, int FirstPercent,
    WorkspaceNodeSnapshot First, WorkspaceNodeSnapshot Second) : WorkspaceNodeSnapshot(Id);

public sealed record WorkspaceSessionLink(Guid OwnerGeneration, Guid SessionId);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, AllowDuplicateProperties = false, MaxDepth = 32)]
[JsonSerializable(typeof(WorkspaceSnapshotPayload))]
internal sealed partial class WorkspaceSnapshotJson : JsonSerializerContext;

internal sealed record WorkspaceSnapshotPayload(WorkspaceWindowSnapshot[] Windows);
