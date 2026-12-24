using System.Text.Json;

namespace AL.Workspaces;

internal static class WorkspaceSnapshotCodec
{
    internal static byte[] Encode(WorkspaceSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (snapshot.Info?.SchemaVersion != WorkspaceSnapshot.CurrentSchemaVersion)
            throw new InvalidDataException("Unsupported workspace snapshot format.");
        WorkspaceSnapshotValidation.Validate(snapshot);
        return JsonSerializer.SerializeToUtf8Bytes(new WorkspaceSnapshotPayload(snapshot.Windows),
            WorkspaceSnapshotJson.Default.WorkspaceSnapshotPayload);
    }

    internal static WorkspaceSnapshot Decode(WorkspaceSnapshotInfo info, byte[] payload)
    {
        ArgumentNullException.ThrowIfNull(info);
        ArgumentNullException.ThrowIfNull(payload);
        var windows = JsonSerializer.Deserialize(payload, WorkspaceSnapshotJson.Default.WorkspaceSnapshotPayload)?.Windows
            ?? throw new InvalidDataException("Invalid workspace snapshot payload.");
        var snapshot = new WorkspaceSnapshot(info, windows);
        WorkspaceSnapshotValidation.Validate(snapshot);
        return snapshot;
    }
}
