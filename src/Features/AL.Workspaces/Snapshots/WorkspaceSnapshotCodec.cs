using System.Text.Json;

namespace AL.Workspaces;

internal static class WorkspaceSnapshotCodec
{
    internal static bool IsSupported(int version) => version is WorkspaceSnapshot.LegacySchemaVersion or
        WorkspaceSnapshot.ScreenSchemaVersion or WorkspaceSnapshot.DisplayNameSchemaVersion or
        WorkspaceSnapshot.MarkerSchemaVersion or WorkspaceSnapshot.ConnectionSchemaVersion or
        WorkspaceSnapshot.CurrentSchemaVersion;

    internal static byte[] Encode(WorkspaceSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (snapshot.Info?.SchemaVersion != WorkspaceSnapshot.CurrentSchemaVersion)
            throw new InvalidDataException("Only the current workspace snapshot format can be written.");
        WorkspaceSnapshotValidation.Validate(snapshot);
        return JsonSerializer.SerializeToUtf8Bytes(new WorkspaceSnapshotPayload(snapshot.Windows),
            WorkspaceSnapshotJson.Default.WorkspaceSnapshotPayload);
    }

    internal static WorkspaceSnapshot Decode(WorkspaceSnapshotInfo info, byte[] payload)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(payload);
        if (!IsSupported(info.SchemaVersion)) throw new InvalidDataException("Unsupported workspace snapshot format.");
        WorkspaceWindowSnapshot[]? windows;
        if (info.SchemaVersion == WorkspaceSnapshot.LegacySchemaVersion)
            windows = JsonSerializer.Deserialize(payload, WorkspaceSnapshotJson.Default.WorkspaceWindowSnapshotArray);
        else
            windows = JsonSerializer.Deserialize(payload, WorkspaceSnapshotJson.Default.WorkspaceSnapshotPayload)?.Windows;
        if (windows is null) throw new InvalidDataException("Invalid workspace snapshot payload.");
        if (info.SchemaVersion == WorkspaceSnapshot.LegacySchemaVersion && windows.Any(window => window is null))
            throw new InvalidDataException("Invalid legacy workspace snapshot payload.");
        var snapshot = new WorkspaceSnapshot(info, windows);
        WorkspaceSnapshotValidation.Validate(snapshot);
        return snapshot;
    }
}
