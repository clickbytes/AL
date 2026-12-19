using System.Text.Json;
using System.Text.Json.Serialization;
using Avalonia.Input;

namespace AL.Desktop;

internal sealed record DesktopPreferences(
    [property: JsonRequired] int Version,
    string Theme,
    string? Shell,
    string? Domain,
    [property: JsonRequired] Key? CommandsShortcut,
    [property: JsonRequired] Key? PaletteShortcut)
{
    internal static DesktopPreferences Default { get; } = new(1, "Carbon", null, null, Key.Space, Key.P);
    internal static IReadOnlyList<Key?> ShortcutKeys { get; } = Array.AsReadOnly<Key?>([Key.Space, Key.P, Key.A, Key.K, null]);

    internal bool IsValid() =>
        Version == Default.Version && TerminalTheme.All.Any(theme => theme.Name == Theme) &&
        IsOptionalId(Shell) && IsOptionalId(Domain) &&
        ShortcutKeys.Contains(CommandsShortcut) && ShortcutKeys.Contains(PaletteShortcut) &&
        (CommandsShortcut is null || CommandsShortcut != PaletteShortcut);

    private static bool IsOptionalId(string? value) => value is null ||
        value.Length is > 0 and <= 128 && !string.IsNullOrWhiteSpace(value) && !value.Any(char.IsControl);
}

[JsonSerializable(typeof(DesktopPreferences))]
internal sealed partial class DesktopPreferencesJson : JsonSerializerContext;

internal sealed class DesktopPreferencesStore(string path)
{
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
        try
        {
            using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            if (input.Length > 16 * 1024)
                return (DesktopPreferences.Default, "Desktop preferences are invalid. Using defaults.");
            var value = JsonSerializer.Deserialize(input, DesktopPreferencesJson.Default.DesktopPreferences);
            return value is not null && value.IsValid()
                ? (value, null)
                : (DesktopPreferences.Default, "Desktop preferences are invalid or use an unsupported version. Using defaults.");
        }
        catch (Exception failure) when (failure is FileNotFoundException or DirectoryNotFoundException)
        {
            return (DesktopPreferences.Default, null);
        }
        catch (JsonException)
        {
            return (DesktopPreferences.Default, "Desktop preferences are damaged. Using defaults.");
        }
    }

    internal void Update(Func<DesktopPreferences, DesktopPreferences> update)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        // Serialize read-modify-write across windows and processes that share the same preferences.
        using var saveLock = new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
        var preferences = update(Read().Preferences);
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
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
