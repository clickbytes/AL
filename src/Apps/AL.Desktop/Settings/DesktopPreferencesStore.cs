using System.Text.Json;
using System.Text.Json.Serialization;

namespace AL.Desktop;

[JsonSerializable(typeof(DesktopPreferences))]
internal sealed partial class DesktopPreferencesJson : JsonSerializerContext;

internal sealed class DesktopPreferencesStore(string path)
{
    private enum PreferencesReadState { Missing, Valid, Invalid, Unsupported }

    internal static DesktopPreferencesStore Open()
    {
        var folder = DesktopDataFolder.Resolve("Desktop", "AL-preferences-tests", "The preferences folder is unavailable.");
        return new DesktopPreferencesStore(Path.Combine(folder, "preferences.json"));
    }

    internal (DesktopPreferences Preferences, string? Message) Read()
    {
        var (state, preferences) = ReadDocument();
        return (preferences, state switch
        {
            PreferencesReadState.Invalid => "Desktop preferences are damaged or invalid. Using defaults.",
            PreferencesReadState.Unsupported => "This version of AL cannot read the saved preferences. Using defaults.",
            _ => null
        });
    }

    private (PreferencesReadState State, DesktopPreferences Preferences) ReadDocument()
    {
        try
        {
            using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            if (input.Length > 16 * 1024)
                return (PreferencesReadState.Invalid, DesktopPreferences.Default);
            using var document = JsonDocument.Parse(input, new JsonDocumentOptions { AllowDuplicateProperties = false });
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty(nameof(DesktopPreferences.Version), out var version) ||
                version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var number))
                return (PreferencesReadState.Invalid, DesktopPreferences.Default);
            if (number != DesktopPreferences.Default.Version)
                return (PreferencesReadState.Unsupported, DesktopPreferences.Default);
            var value = VersionedJsonFile.Read(root, DesktopPreferencesJson.Default.DesktopPreferences);
            return value is not null && value.IsValid()
                ? (PreferencesReadState.Valid, value)
                : (PreferencesReadState.Invalid, DesktopPreferences.Default);
        }
        catch (Exception failure) when (failure is FileNotFoundException or DirectoryNotFoundException)
        {
            return (PreferencesReadState.Missing, DesktopPreferences.Default);
        }
        catch (JsonException)
        {
            return (PreferencesReadState.Invalid, DesktopPreferences.Default);
        }
    }

    internal DesktopPreferences Update(Func<DesktopPreferences, DesktopPreferences> update)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        // Serialize read-modify-write across windows and processes that share the same preferences.
        using var saveLock = new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
        var (state, current) = ReadDocument();
        if (state == PreferencesReadState.Unsupported)
            throw new InvalidOperationException("Preferences use an unsupported version. Open them with a compatible version of AL.");
        if (state == PreferencesReadState.Invalid)
            throw new InvalidOperationException("Preferences could not be saved. Back up and repair preferences.json before retrying.");
        var preferences = update(current);
        if (!preferences.IsValid())
            throw new InvalidOperationException("The selected preferences are invalid.");

        AtomicFile.Write(path, output => VersionedJsonFile.Write(output, preferences, DesktopPreferencesJson.Default.DesktopPreferences));
        return preferences;
    }
}
