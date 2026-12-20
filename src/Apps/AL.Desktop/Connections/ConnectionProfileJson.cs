using System.Text.Json.Serialization;

namespace AL.Desktop;

[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(ConnectionProfileDocument))]
internal partial class ConnectionProfileJson : JsonSerializerContext;

internal sealed record ConnectionProfileDocument(int Version, IReadOnlyList<ConnectionProfile> Profiles)
{
    internal const int CurrentVersion = 1;

    internal bool IsValid() => Version == CurrentVersion && Profiles is not null &&
        Profiles.All(profile => profile is not null && profile.IsValid()) &&
        Profiles.Select(profile => profile.Id).Distinct().Count() == Profiles.Count;
}
