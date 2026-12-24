using System.Text.Json.Serialization;
using AL.Session.Contracts;

namespace AL.Desktop;

[JsonSerializable(typeof(DesktopPreferences))]
internal sealed partial class DesktopPreferencesJson : JsonSerializerContext;

internal sealed class DesktopPreferencesStore(string path)
{
    private const int MaximumBytes = 16 * 1024;

    internal static DesktopPreferencesStore Open()
    {
        var folder = DesktopDataFolder.Resolve("Desktop", "AL-preferences-tests", "The preferences folder is unavailable.", out _);
        return new DesktopPreferencesStore(Path.Combine(folder, "preferences.json"));
    }

    internal (DesktopPreferences Preferences, string? Message) Read()
    {
        var (state, preferences) = ReadDocument();
        return (preferences, state switch
        {
            JsonFileState.Invalid => "Desktop preferences are damaged or invalid. Using defaults.",
            JsonFileState.Unsupported => "This version of AL cannot read the saved preferences. Using defaults.",
            _ => null
        });
    }

    /// <summary>A terminal must start even when the file cannot be read. Settings still use <see cref="Read"/>.</summary>
    internal (DesktopPreferences Preferences, string? Problem) ReadForStart()
    {
        try { return (Read().Preferences, null); }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            return (DesktopPreferences.Default, "Desktop settings could not be read. Using defaults.");
        }
    }

    private (JsonFileState State, DesktopPreferences Preferences) ReadDocument()
    {
        var (state, value) = VersionedJsonFile.Read(path, DesktopPreferencesJson.Default.DesktopPreferences,
            DesktopPreferences.Default.Version, MaximumBytes, preferences => preferences.IsValid());
        value ??= DesktopPreferences.Default;
        // An earlier Desktop could save the name that asks a newer host for the user's startup files.
        return (state, value.Shell is { } shell ? value with { Shell = KnownShells.Parse(shell).Id } : value);
    }

    internal DesktopPreferences Update(Func<DesktopPreferences, DesktopPreferences> update)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        // Serialize read-modify-write across windows and processes that share the same preferences.
        using var saveLock = new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
        var (state, current) = ReadDocument();
        if (state == JsonFileState.Unsupported)
            throw new InvalidOperationException("Preferences use an unsupported version. Open them with a compatible version of AL.");
        if (state == JsonFileState.Invalid)
            throw new InvalidOperationException("Preferences could not be saved. Back up and repair preferences.json before retrying.");
        var preferences = update(current);
        if (!preferences.IsValid())
            throw new InvalidOperationException("The selected preferences are invalid.");

        VersionedJsonFile.Write(path, preferences, DesktopPreferencesJson.Default.DesktopPreferences, MaximumBytes,
            "The settings are too long to save. Shorten the arguments of the custom shell.");
        return preferences;
    }
}
