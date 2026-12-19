using System.Text.Json;
using System.Text.Json.Serialization;

namespace AL.Desktop;

[JsonSerializable(typeof(DesktopPreferences))]
internal sealed partial class DesktopPreferencesJson : JsonSerializerContext;

internal sealed class DesktopPreferencesStore(string path)
{
    private enum DocumentState { Missing, Valid, Invalid, Unsupported }

    internal static DesktopPreferencesStore Open()
    {
        var isolated = Guid.TryParse(Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE"), out var instance)
            && instance != Guid.Empty;
        var folder = isolated
            ? Path.Combine(Path.GetTempPath(), "AL-preferences-tests", instance.ToString("N"))
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AL", "Desktop");
        if (!Path.IsPathFullyQualified(folder))
            throw new InvalidOperationException("The preferences folder is unavailable.");
        return new DesktopPreferencesStore(Path.Combine(folder, "preferences.json"));
    }

    internal (DesktopPreferences Preferences, string? Message) Read()
    {
        var (state, preferences) = ReadDocument();
        return (preferences, state switch
        {
            DocumentState.Invalid => "Desktop preferences are damaged or invalid. Using defaults.",
            DocumentState.Unsupported => "This version of AL cannot read the saved preferences. Using defaults.",
            _ => null
        });
    }

    private (DocumentState State, DesktopPreferences Preferences) ReadDocument()
    {
        try
        {
            using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            if (input.Length > 16 * 1024)
                return (DocumentState.Invalid, DesktopPreferences.Default);
            using var document = JsonDocument.Parse(input, new JsonDocumentOptions { AllowDuplicateProperties = false });
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty(nameof(DesktopPreferences.Version), out var version) ||
                version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var number))
                return (DocumentState.Invalid, DesktopPreferences.Default);
            if (number != DesktopPreferences.Default.Version)
                return (DocumentState.Unsupported, DesktopPreferences.Default);
            var value = root.Deserialize(DesktopPreferencesJson.Default.DesktopPreferences);
            return value is not null && value.IsValid()
                ? (DocumentState.Valid, value)
                : (DocumentState.Invalid, DesktopPreferences.Default);
        }
        catch (Exception failure) when (failure is FileNotFoundException or DirectoryNotFoundException)
        {
            return (DocumentState.Missing, DesktopPreferences.Default);
        }
        catch (JsonException)
        {
            return (DocumentState.Invalid, DesktopPreferences.Default);
        }
    }

    internal DesktopPreferences Update(Func<DesktopPreferences, DesktopPreferences> update)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        // Serialize read-modify-write across windows and processes that share the same preferences.
        using var saveLock = new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
        var (state, current) = ReadDocument();
        if (state == DocumentState.Unsupported)
            throw new InvalidOperationException("Preferences use an unsupported version. Open them with a compatible version of AL.");
        if (state == DocumentState.Invalid)
            throw new InvalidOperationException("Preferences could not be saved. Back up and repair preferences.json before retrying.");
        var preferences = update(current);
        if (!preferences.IsValid())
            throw new InvalidOperationException("The selected preferences are invalid.");

        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(output, preferences, DesktopPreferencesJson.Default.DesktopPreferences);
                output.Flush(flushToDisk: true);
            }
            File.Move(temporary, path, overwrite: true);
            return preferences;
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
