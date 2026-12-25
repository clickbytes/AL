using System.Text.Json.Serialization;
using AL.Agents;

namespace AL.Desktop;

internal sealed record AcceptedProjectSetting(string AdapterId, string Folder, string[] Names, bool Unreadable);

internal sealed record AcceptedProjectSettingsDocument(int Version, AcceptedProjectSetting[] Entries);

[JsonSerializable(typeof(AcceptedProjectSettingsDocument))]
internal sealed partial class AcceptedProjectSettingsJson : JsonSerializerContext;

/// <summary>
/// The findings of project settings that the user started an agent with, per agent and folder. Only names are kept.
/// A file that cannot be read or written means that AL asks again.
/// </summary>
internal sealed class AcceptedProjectSettings(string path)
{
    private const int Version = 1;
    private const int MaximumEntries = 200;
    private const int MaximumBytes = 512 * 1024;
    private static readonly Lock Gate = new();

    internal static AcceptedProjectSettings Open() => new(Path.Combine(DesktopDataFolder.Resolve("Approvals",
        "AL-approval-tests", "The approvals folder is unavailable.", out _), "accepted-project-settings.json"));

    /// <summary>True when the user accepted exactly these findings for this folder.</summary>
    internal bool Covers(string adapterId, string folder, AgentLoginSettings found)
    {
        lock (Gate)
            return Read().Any(entry => Same(entry, adapterId, folder) && entry.Unreadable == found.Unreadable &&
                entry.Names.SequenceEqual(Names(found), StringComparer.Ordinal));
    }

    /// <summary>Keeps the findings in place of earlier ones. A clean result forgets the folder.</summary>
    internal void Remember(string adapterId, string folder, AgentLoginSettings found)
    {
        lock (Gate)
        {
            var known = Read();
            var others = known.Where(entry => !Same(entry, adapterId, folder)).ToList();
            var clean = found is { Unreadable: false, Overrides.Count: 0 };
            if (clean && others.Count == known.Length) return;
            if (!clean) others.Add(new(adapterId, Full(folder), Names(found), found.Unreadable));
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                VersionedJsonFile.Write(path,
                    new AcceptedProjectSettingsDocument(Version, [.. others.TakeLast(MaximumEntries)]),
                    AcceptedProjectSettingsJson.Default.AcceptedProjectSettingsDocument, MaximumBytes);
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                UiFailureReporter.Record(failure, "Accepted project settings");
            }
        }
    }

    private AcceptedProjectSetting[] Read()
    {
        try
        {
            return VersionedJsonFile.Read(path, AcceptedProjectSettingsJson.Default.AcceptedProjectSettingsDocument,
                Version, MaximumBytes, document => document.Entries is { Length: <= MaximumEntries } entries &&
                    entries.All(entry => entry is { AdapterId: not null, Folder: not null, Names: not null }))
                .Value?.Entries ?? [];
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException) { return []; }
    }

    private static string[] Names(AgentLoginSettings found) => [.. found.Overrides.Order(StringComparer.Ordinal)];

    private static string Full(string folder) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));

    private static bool Same(AcceptedProjectSetting entry, string adapterId, string folder) =>
        entry.AdapterId == adapterId && string.Equals(entry.Folder, Full(folder), StringComparison.OrdinalIgnoreCase);
}
